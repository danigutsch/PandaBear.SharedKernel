using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>
/// Starts the programs that sign with the key of the person who runs the command. The Git configuration, the SSH and GPG
/// agents and the askpass program of that person stay available on purpose. Forge tokens are removed, and so is every
/// <c>GIT_*</c> variable that is not a setting of the person, such as the <c>GIT_DIR</c> and <c>GIT_INDEX_FILE</c> of a hook.
/// </summary>
/// <param name="resolver">Finds the executables.</param>
/// <param name="environment">Variables that replace or, with <see langword="null"/>, remove an inherited one.</param>
/// <param name="timeout">The time limit of a local call.</param>
/// <param name="interactiveTimeout">The time limit of a call that signs or connects, which can wait for a passphrase or a touch.</param>
internal sealed class SigningHost(
    IExecutableResolver resolver, IReadOnlyDictionary<string, string?> environment, TimeSpan timeout, TimeSpan interactiveTimeout)
{
    private const int MaxStreamBytes = 1024 * 1024;

    private static readonly HashSet<string> OperatorVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "GIT_ALLOW_PROTOCOL", "GIT_ASKPASS", "GIT_AUTHOR_EMAIL", "GIT_AUTHOR_NAME", "GIT_COMMITTER_EMAIL", "GIT_COMMITTER_NAME",
        "GIT_CONFIG_COUNT", "GIT_CONFIG_GLOBAL", "GIT_CONFIG_NOSYSTEM", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_SYSTEM",
        "GIT_PROTOCOL_FROM_USER", "GIT_SSH", "GIT_SSH_COMMAND", "GIT_SSH_VARIANT", "GIT_TERMINAL_PROMPT",
    };

    private static readonly string[] OperatorPrefixes = ["GIT_CONFIG_KEY_", "GIT_CONFIG_VALUE_", "GIT_SSL_", "GIT_PROXY_SSL_"];

    private readonly BoundedProcessRunner _runner = new(timeout);
    private readonly BoundedProcessRunner _interactiveRunner = new(interactiveTimeout);

    /// <summary>Gets the host that the commands use: this process environment, 30 seconds for a local call and 5 minutes for an interactive one.</summary>
    public static SigningHost Default { get; } = new(
        PathExecutableResolver.Default, new Dictionary<string, string?>(StringComparer.Ordinal), GitStartInfo.Timeout, TimeSpan.FromMinutes(5));

    /// <summary>Describes a run of <paramref name="command"/>, a name or a fully qualified path, in <paramref name="directory"/>.</summary>
    /// <exception cref="InvalidOperationException">No absolute <c>PATH</c> directory contains the command.</exception>
    public ProcessStartInfo Describe(string command, string directory, IEnumerable<string> arguments)
    {
        var executable = Path.IsPathFullyQualified(command) ? command : resolver.Find(command);
        if (executable is null || !Path.IsPathFullyQualified(executable))
        {
            throw new InvalidOperationException($"No absolute PATH directory contains {command}.");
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

    private static bool MayReachChild(string name) =>
        !name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
        || OperatorVariables.Contains(name)
        || Array.Exists(OperatorPrefixes, prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
