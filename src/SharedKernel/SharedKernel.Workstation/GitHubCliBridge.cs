using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Prepares one GitHub CLI to run with the login that another one keeps in its keyring. It guards against sending the token to another host by
/// mistake. It is not a boundary against its caller, which runs as the same account and can start the program that holds the login itself.
/// </summary>
/// <remarks>
/// The bridge puts the token only into the environment of the program, never into a file, an argument, or a message. It runs on Linux.
/// </remarks>
public sealed class GitHubCliBridge
{
    private const int MaxTokenLength = 16384;

    private static readonly string[] Variables =
        ["GH_TOKEN", "GITHUB_TOKEN", "GH_ENTERPRISE_TOKEN", "GITHUB_ENTERPRISE_TOKEN", "GH_HOST", "GH_REPO", "GH_CONFIG_DIR"];

    private readonly GitHubCliBridgeDeclaration _declaration;
    private readonly IProcessRunner _runner;
    private readonly string _home;
    private readonly string? _runtimeDirectory;

    /// <summary>Creates the bridge.</summary>
    /// <param name="declaration">The two installations and the host.</param>
    /// <param name="runner">Runs <c>/usr/bin/test</c> and the GitHub CLI that holds the login. Give it a time limit.</param>
    /// <param name="home">The absolute home directory of the account.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account (<c>XDG_RUNTIME_DIR</c>), or <see langword="null"/> when it has none.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid, or <paramref name="home"/> is not absolute.</exception>
    public GitHubCliBridge(GitHubCliBridgeDeclaration declaration, IProcessRunner runner, string home, string? runtimeDirectory)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(home);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(home) ? null : "The home directory must be absolute.", nameof(home));
        _declaration = declaration;
        _runner = runner;
        _home = home;
        _runtimeDirectory = runtimeDirectory;
    }

    /// <summary>Checks the arguments and prepares the program that runs them.</summary>
    /// <param name="arguments">The arguments of the GitHub CLI.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The program that must take the place of this process.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The arguments are refused, a program cannot be used, the runtime directory is not private, or the keyring has no login for the host. The
    /// message never has the output of a program, which could hold the token.
    /// </exception>
    public async Task<GitHubCliLaunch> Prepare(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var isAuthentication = new GitHubCliArguments(_declaration.Host).IsAuthentication(arguments);
        var environment = Variables.ToDictionary(static name => name, static _ => (string?)null, StringComparer.Ordinal);
        var credentialCli = await Executable("credentialCli", _declaration.CredentialCli, cancellationToken).ConfigureAwait(false);
        if (isAuthentication)
        {
            return new GitHubCliLaunch(credentialCli, environment, ownerOnlyFiles: false);
        }

        var cli = await Executable("cli", _declaration.Cli, cancellationToken).ConfigureAwait(false);
        environment["GH_CONFIG_DIR"] = await PrivateConfiguration(cancellationToken).ConfigureAwait(false);
        environment["GH_HOST"] = _declaration.Host;
        environment[TokenVariable(_declaration.Host)] = await Token(credentialCli, cancellationToken).ConfigureAwait(false);
        return new GitHubCliLaunch(cli, environment, ownerOnlyFiles: true);
    }

    /// <summary>Returns the variable in which the GitHub CLI expects the token of a host.</summary>
    private static string TokenVariable(string host) =>
        host is "github.com" or "github.localhost" || host.EndsWith(".ghe.com", StringComparison.Ordinal) ? "GH_TOKEN" : "GH_ENTERPRISE_TOKEN";

    private async Task<string> Executable(string property, string declared, CancellationToken cancellationToken)
    {
        var path = Resolve(declared);
        if (!File.Exists(path) || !await Test(cancellationToken, "-x", path).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The program of {property} does not exist or cannot be executed.");
        }

        string?[] wrappers = [_declaration.Shim is { } shim ? Resolve(shim) : null, Environment.ProcessPath];
        foreach (var wrapper in wrappers.OfType<string>())
        {
            if (await Test(cancellationToken, path, "-ef", wrapper).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"The program of {property} is the file that starts the bridge.");
            }
        }

        return path;
    }

    /// <summary>
    /// Returns a path for the configuration of the GitHub CLI that does not exist, so no stored login of the account is used, in a directory
    /// that only the account can write.
    /// </summary>
    private async Task<string> PrivateConfiguration(CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("The bridge runs on Linux.");
        }

        if (_runtimeDirectory is not { } runtime
            || !Path.IsPathFullyQualified(runtime)
            || !Directory.Exists(runtime)
            || (File.GetUnixFileMode(runtime) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0
            || !await Test(cancellationToken, "-O", runtime).ConfigureAwait(false))
        {
            throw new InvalidOperationException("XDG_RUNTIME_DIR must name a directory that belongs to the account and that no other account can write.");
        }

        var configuration = Path.Join(runtime, $"gh-bridge.{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(configuration, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(configuration);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("The directory in XDG_RUNTIME_DIR cannot be written.", exception);
        }

        return configuration;
    }

    private async Task<string> Token(string credentialCli, CancellationToken cancellationToken)
    {
        // WHY: One query selects the active account, where its token is stored, and the token, so they cannot belong to different accounts.
        var filter = $".hosts[\"{_declaration.Host}\"][] | select(.active == true and .tokenSource == \"keyring\") | .token";
        var startInfo = HostProgram.StartInfo(
            credentialCli, "auth", "status", "--hostname", _declaration.Host, "--json", "hosts", "--show-token", "--jq", filter);
        ProcessEnvironment.Remove(startInfo, Variables);
        var output = await RunQuietly(startInfo, cancellationToken).ConfigureAwait(false);
        var token = output?.ExitCode == 0 ? output.StandardOutput.TrimEnd('\r', '\n') : string.Empty;
        return IsToken(token)
            ? token
            : throw new InvalidOperationException($"The keyring of the program of credentialCli has no active login for {_declaration.Host}.");
    }

    private static bool IsToken(string value) =>
        value.Length is > 0 and <= MaxTokenLength && value != "null" && value.All(static character => character is > ' ' and <= '~');

    private async Task<bool> Test(CancellationToken cancellationToken, params string[] arguments) =>
        await RunQuietly(HostProgram.StartInfo("/usr/bin/test", arguments), cancellationToken).ConfigureAwait(false) is { ExitCode: 0 };

    /// <summary>Runs a program and returns <see langword="null"/> when it cannot run, without the reason, which could hold its output.</summary>
    private async Task<ProcessOutput?> RunQuietly(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        try
        {
            return await _runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            return null;
        }
    }

    private string Resolve(string path) => path.StartsWith("~/", StringComparison.Ordinal) ? Path.Join(_home, path[2..]) : path;
}
