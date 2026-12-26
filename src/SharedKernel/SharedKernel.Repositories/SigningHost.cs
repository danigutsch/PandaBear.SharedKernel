using System.Diagnostics;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Starts the programs that sign with the key of the person who runs the command. The Git configuration, the SSH and GPG
/// agents and the askpass program of that person stay available on purpose. Forge tokens are removed, and so is every
/// <c>GIT_*</c> variable that is not a setting of the person, such as the <c>GIT_DIR</c> and <c>GIT_INDEX_FILE</c> of a hook.
/// </summary>
/// <param name="findProgramsIn">Creates what finds the executables in a <c>PATH</c>, which can be <see langword="null"/>.</param>
/// <param name="environment">Variables that replace or, with <see langword="null"/>, remove an inherited one.</param>
/// <param name="timeout">The time limit of a local call.</param>
/// <param name="interactiveTimeout">The time limit of a call that signs or connects, which can wait for a passphrase or a touch.</param>
/// <param name="mayHoldPrograms">Decides about a directory of the <c>PATH</c> and about an executable. Without it, every absolute path may.</param>
internal sealed class SigningHost(
    Func<string?, IExecutableResolver> findProgramsIn, IReadOnlyDictionary<string, string?> environment,
    TimeSpan timeout, TimeSpan interactiveTimeout, Func<string, bool>? mayHoldPrograms = null)
{
    private const string PathVariable = "PATH";
    private const int MaxStreamBytes = 1024 * 1024;
    private const string GitName = ".git";
    private const string LinkPrefix = "gitdir: ";
    private const int MaxLinkFileBytes = 8 * 1024;

    private static readonly HashSet<string> OperatorVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "GIT_ALLOW_PROTOCOL", "GIT_ASKPASS", "GIT_AUTHOR_EMAIL", "GIT_AUTHOR_NAME", "GIT_COMMITTER_EMAIL", "GIT_COMMITTER_NAME",
        "GIT_CONFIG_COUNT", "GIT_CONFIG_GLOBAL", "GIT_CONFIG_NOSYSTEM", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_SYSTEM",
        "GIT_PROTOCOL_FROM_USER", "GIT_SSH", "GIT_SSH_COMMAND", "GIT_SSH_VARIANT", "GIT_TERMINAL_PROMPT",
    };

    private static readonly string[] OperatorPrefixes = ["GIT_CONFIG_KEY_", "GIT_CONFIG_VALUE_", "GIT_SSL_", "GIT_PROXY_SSL_"];

    private readonly Lazy<string?> _searchPath = new(() => FilterSearchPath(environment, mayHoldPrograms));
    private readonly BoundedProcessRunner _runner = new(timeout);
    private readonly BoundedProcessRunner _interactiveRunner = new(interactiveTimeout);

    /// <summary>Gets the host that the commands use: this process environment, 30 seconds for a local call and 5 minutes for an interactive one.</summary>
    public static SigningHost Default { get; } = new(
        static path => new PathExecutableResolver(path, OperatingSystem.IsWindows()), new Dictionary<string, string?>(StringComparer.Ordinal), GitStartInfo.Timeout, TimeSpan.FromMinutes(5));

    /// <summary>
    /// Returns a host that starts no program and gives its children no <c>PATH</c> directory for which
    /// <paramref name="mayHold"/> returns <see langword="false"/>.
    /// </summary>
    public SigningHost Restrict(Func<string, bool> mayHold) => new(findProgramsIn, environment, timeout, interactiveTimeout, mayHold);

    /// <summary>
    /// Returns a host that starts no program of a checkout around one of the paths, also when a path does not exist yet. A
    /// path without a checkout around it restricts nothing.
    /// </summary>
    /// <exception cref="IOException">A path has too many links.</exception>
    public SigningHost RestrictAround(params string[] paths)
    {
        var roots = FindRoots(paths.SelectMany(FindCheckouts));
        return Restrict(path => IsOutside(path, roots));
    }

    /// <summary>
    /// Finds without Git each checkout on the way up from a path, and the Git directory that it links to. Every one counts,
    /// because Git skips a <c>.git</c> that it cannot use.
    /// </summary>
    /// <exception cref="IOException">The path has too many links.</exception>
    public static string[] FindCheckouts(string path)
    {
        var checkouts = Ancestors(Path.GetFullPath(path)).Concat(Ancestors(FilePaths.ResolveLinks(path)))
            .Distinct(StringComparer.Ordinal).Where(static ancestor => Path.Exists(Path.Join(ancestor, GitName))).ToArray();
        return [.. checkouts, .. checkouts.Select(FindLinkedDirectory).OfType<string>()];
    }

    /// <summary>
    /// Returns the directories, their resolved paths and, for each path in a <c>.git</c> directory, such as that of a linked
    /// worktree or a submodule, the checkout around it.
    /// </summary>
    /// <exception cref="IOException">A path has too many links.</exception>
    public static string[] FindRoots(IEnumerable<string> directories) =>
    [
        .. directories.SelectMany(static directory => (string[])[Path.GetFullPath(directory), FilePaths.ResolveLinks(directory)])
            .SelectMany(static directory => Ancestors(directory)
                .Where(static ancestor => Path.GetFileName(ancestor) == GitName).Select(Path.GetDirectoryName).OfType<string>().Prepend(directory))
            .Distinct(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Returns whether a path is outside every root, also with every link on the way to it. A path that cannot be resolved
    /// is not.
    /// </summary>
    public static bool IsOutside(string path, string[] roots)
    {
        try
        {
            var current = Path.GetFullPath(path);
            for (var links = 0; links <= FilePaths.MaxLinks; links++)
            {
                if (Ancestors(current).Any(ancestor => roots.Contains(ancestor, StringComparer.OrdinalIgnoreCase)))
                {
                    return false;
                }

                if (Ancestors(current).Reverse().FirstOrDefault(static ancestor => new FileInfo(ancestor).LinkTarget is not null) is not { } link)
                {
                    return true;
                }

                var target = Path.GetFullPath(new FileInfo(link).LinkTarget!, Path.GetDirectoryName(link)!);
                current = Path.GetFullPath(Path.GetRelativePath(link, current), target);
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Returns a variable as the run inherits it, or <see langword="null"/>.</summary>
    public string? FindVariable(string name) => FindVariable(environment, name);

    /// <summary>Returns the home directory of the person, which Git and a shell read from <c>HOME</c>.</summary>
    public string FindHome() =>
        FindVariable("HOME") is { Length: > 0 } home ? home : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Finds a program in the <c>PATH</c> that the children get, or returns <see langword="null"/>.</summary>
    public string? FindProgram(string name) => findProgramsIn(_searchPath.Value).Find(name);

    /// <summary>Describes a run of <paramref name="command"/>, a name or a fully qualified path, in <paramref name="directory"/>.</summary>
    /// <exception cref="InvalidOperationException">No absolute <c>PATH</c> directory contains the command, or it must not start.</exception>
    public ProcessStartInfo Describe(string command, string directory, IEnumerable<string> arguments)
    {
        var executable = Path.IsPathFullyQualified(command) ? command : FindProgram(command);
        if (executable is null || !Path.IsPathFullyQualified(executable))
        {
            throw new InvalidOperationException($"No absolute PATH directory contains {command}.");
        }

        if (mayHoldPrograms is not null && !mayHoldPrograms(executable))
        {
            throw new InvalidOperationException($"The program {command} is inside the repository or a link into it, so it is not started.");
        }

        ProcessStartInfo start = new(executable) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = directory };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment.Remove(name);
            if (value is not null)
            {
                start.Environment[name] = value;
            }
        }

        ProcessEnvironment.Remove(start, [PathVariable]);
        if (_searchPath.Value is { } searchPath)
        {
            start.Environment[PathVariable] = searchPath;
        }

        ProcessEnvironment.RemoveForgeTokens(start);
        ProcessEnvironment.Remove(start, start.Environment.Keys.Where(static name => !MayReachChild(name)).ToArray());
        return start;
    }

    /// <summary>Runs a described program with bounded time and output.</summary>
    /// <param name="start">What <see cref="Describe"/> returned.</param>
    /// <param name="input">The bytes for its standard input.</param>
    /// <param name="interactive">Whether it can wait for the person.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program cannot start or writes more than 1 MiB to one stream.</exception>
    /// <exception cref="TimeoutException">The program does not finish in time; it has been stopped.</exception>
    public async Task<CapturedProcessOutput> Run(ProcessStartInfo start, ReadOnlyMemory<byte> input, bool interactive, CancellationToken cancellationToken) =>
        await (interactive ? _interactiveRunner : _runner).Capture(start, input, MaxStreamBytes, MaxStreamBytes, cancellationToken).ConfigureAwait(false);

    private static string? FindVariable(IReadOnlyDictionary<string, string?> environment, string name) =>
        environment.TryGetValue(name, out var replaced) ? replaced : Environment.GetEnvironmentVariable(name);

    /// <summary>Returns the absolute directories that may hold programs, or <see langword="null"/> when none is left.</summary>
    private static string? FilterSearchPath(IReadOnlyDictionary<string, string?> environment, Func<string, bool>? mayHoldPrograms)
    {
        var directories = (FindVariable(environment, PathVariable) ?? string.Empty).Split(Path.PathSeparator)
            .Where(directory => Path.IsPathFullyQualified(directory.Trim('"')) && mayHoldPrograms?.Invoke(directory.Trim('"')) != false);
        return string.Join(Path.PathSeparator, directories) is { Length: > 0 } filtered ? filtered : null;
    }

    /// <summary>Returns the Git directory that a <c>.git</c> file names, or that a <c>.git</c> link leads to.</summary>
    private static string? FindLinkedDirectory(string checkout)
    {
        var entry = Path.Join(checkout, GitName);
        if (Directory.Exists(entry))
        {
            return entry;
        }

        if (new FileInfo(entry).Length is 0 or > MaxLinkFileBytes)
        {
            return null;
        }

        var text = File.ReadAllText(entry);
        return text.StartsWith(LinkPrefix, StringComparison.Ordinal) && text[LinkPrefix.Length..].TrimEnd('\r', '\n') is { Length: > 0 } target
            ? Path.GetFullPath(target, checkout)
            : null;
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            yield return current;
        }
    }

    private static bool MayReachChild(string name) =>
        !name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
        || OperatorVariables.Contains(name)
        || Array.Exists(OperatorPrefixes, prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
