using System.Diagnostics;

namespace SharedKernel.Processes;

/// <summary>
/// Runs each program through <c>/usr/bin/sudo</c> with a fixed environment, so neither <c>PATH</c> nor another variable of the caller
/// selects or changes what runs elevated. The caller decides whether elevation is allowed before it uses this runner, and calls
/// <see cref="Forget"/> when its elevated work ends, also after a failure or a cancellation.
/// </summary>
public sealed class SudoProcessRunner : IProcessRunner
{
    private const string Sudo = "/usr/bin/sudo";
    private const int MaxDetailLength = 200;
    private static readonly string[] FixedEnvironment = ["PATH=/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL=C"];

    private readonly IProcessRunner _inner;
    private readonly string[] _environment;
    private bool _hasRun;

    /// <summary>Creates a runner whose programs get only the fixed <c>PATH</c> and the <c>C</c> locale.</summary>
    /// <param name="inner">Runs <c>sudo</c>. It must be the runner of the host itself, never one that replaces programs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    public SudoProcessRunner(IProcessRunner inner)
        : this(inner, new Dictionary<string, string>())
    {
    }

    /// <summary>Creates a runner whose programs also get <paramref name="environment"/>.</summary>
    /// <param name="inner">Runs <c>sudo</c>. It must be the runner of the host itself, never one that replaces programs.</param>
    /// <param name="environment">
    /// Further variables of the elevated programs, such as <c>DEBIAN_FRONTEND</c>. They appear in the arguments of <c>sudo</c>, which every
    /// account can read, so they never hold a secret.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A name is not made of ASCII letters, digits and underscores, starts with a digit, or is <c>PATH</c> or <c>LC_ALL</c>, which are fixed;
    /// or a value is <see langword="null"/> or has a null character.
    /// </exception>
    public SudoProcessRunner(IProcessRunner inner, IReadOnlyDictionary<string, string> environment)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(environment);
        foreach (var (name, value) in environment)
        {
            if (!IsAllowed(name) || value is null || value.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException($"The variable {name} cannot be given to an elevated program.", nameof(environment));
            }
        }

        _inner = inner;
        _environment = [.. FixedEnvironment, .. environment.Select(static variable => $"{variable.Key}={variable.Value}")];
    }

    /// <summary>
    /// Gets whether <c>sudo</c> fails instead of asking for a password (<c>sudo -n</c>), for a preview that must not prompt. A program then
    /// runs only when the account needs no password or <c>sudo</c> still has cached credentials.
    /// </summary>
    public bool NonInteractive { get; init; }

    /// <summary>
    /// Gets whether <c>sudo</c> can still have credentials that a program of this runner made it cache, so a program that the account can
    /// replace could elevate with them.
    /// </summary>
    public bool MayHaveCredentials => _hasRun;

    /// <inheritdoc />
    /// <remarks>
    /// The program and its arguments of <paramref name="startInfo"/> become arguments of <c>sudo</c>. The environment of
    /// <paramref name="startInfo"/> reaches only <c>sudo</c> itself.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The path of the program is not absolute, or contains an equals sign.</exception>
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (!startInfo.FileName.StartsWith('/', StringComparison.Ordinal))
        {
            throw new ArgumentException("The executable must be an absolute path.", nameof(startInfo));
        }

        // WHY: env reads such a path as a variable and would run the first argument, found on PATH, as root.
        if (startInfo.FileName.Contains('=', StringComparison.Ordinal))
        {
            throw new ArgumentException("The path of the executable must not contain an equals sign.", nameof(startInfo));
        }

        string[] prefix = NonInteractive ? ["-n", "--"] : ["--"];
        string[] arguments = [.. prefix, "/usr/bin/env", "-i", .. _environment, startInfo.FileName, .. startInfo.ArgumentList];
        startInfo.FileName = Sudo;
        startInfo.ArgumentList.Clear();
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        _hasRun = true;
        return await _inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes <c>sudo</c> forget the credentials that it cached for this session (<c>sudo -k</c>), so no later program can elevate with them. It
    /// runs nothing when no program ran through this runner since the last success, or when <c>sudo</c> does not exist. Pass
    /// <see cref="CancellationToken.None"/> after a cancellation, because a canceled token would leave the credentials in place.
    /// </summary>
    /// <param name="observer">Runs the read-only program that looks for <c>sudo</c>.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns><see langword="null"/> when no credentials of this runner stay cached, or why they may stay.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="observer"/> is <see langword="null"/>.</exception>
    public async Task<string?> Forget(IProcessRunner observer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!_hasRun || await IsMissing(observer, cancellationToken).ConfigureAwait(false))
        {
            _hasRun = false;
            return null;
        }

        var failure = await Failure(_inner, Sudo, "sudo", ["-k"], cancellationToken).ConfigureAwait(false);
        _hasRun = failure is not null;
        return failure;
    }

    /// <summary>Reports whether <c>sudo</c> certainly does not exist. Any other failure to read it counts as existing.</summary>
    private static async Task<bool> IsMissing(IProcessRunner observer, CancellationToken cancellationToken)
    {
        var failure = await Failure(observer, "/usr/bin/stat", "stat", ["--format=%f", "--", Sudo], cancellationToken).ConfigureAwait(false);

        // WHY: The error of a stat that cannot start can end with the same words, and says nothing about sudo.
        return failure is not null
            && failure.StartsWith("stat failed", StringComparison.Ordinal)
            && failure.Contains("No such file or directory", StringComparison.Ordinal);
    }

    /// <summary>Runs a program and describes why it failed, or returns <see langword="null"/>. Only a cancellation propagates.</summary>
    private static async Task<string?> Failure(
        IProcessRunner runner, string executable, string tool, string[] arguments, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(executable, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        };
        startInfo.Environment["LC_ALL"] = "C";
        startInfo.Environment.Remove("LANGUAGE");
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        try
        {
            var output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
            return output.ExitCode == 0 ? null : $"{tool} failed with exit code {output.ExitCode}.{Detail(output.StandardError)}";
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            return $"{tool} could not run: {exception.Message}";
        }
    }

    /// <summary>Returns the first non-blank line of an error output without control characters, cut to a safe length.</summary>
    private static string Detail(string standardError)
    {
        var line = standardError.Split('\n').Select(static text => text.Trim()).FirstOrDefault(static text => text.Length > 0);
        return line is null
            ? string.Empty
            : " " + string.Concat(line.Take(MaxDetailLength).Select(static character => char.IsControl(character) ? ' ' : character));
    }

    private static bool IsAllowed(string name) =>
        name.Length > 0
        && !char.IsAsciiDigit(name[0])
        && name.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_')
        && name is not ("PATH" or "LC_ALL");
}
