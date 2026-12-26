namespace SharedKernel.Workstation;

/// <summary>
/// Two installations of the GitHub CLI: one runs the commands, and the other one holds the login in its keyring, such as the Windows one
/// for a Linux system in WSL. A path is absolute or starts with <c>~/</c>, which is the home directory.
/// </summary>
/// <param name="host">The only GitHub host that the bridge serves, such as <c>github.com</c>.</param>
/// <param name="credentialCli">The GitHub CLI that holds the login. It also runs every <c>gh auth</c> command.</param>
/// <param name="cli">The GitHub CLI that runs every other command.</param>
/// <param name="shim">
/// The file that stands before <paramref name="cli"/> on <c>PATH</c> and starts the bridge, or <see langword="null"/>. Neither program may be
/// this file, because the bridge would then start itself without end.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class GitHubCliBridgeDeclaration(string host, string credentialCli, string cli, string? shim = null)
{
    /// <summary>Gets the only GitHub host that the bridge serves.</summary>
    public string Host { get; } = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>Gets the GitHub CLI that holds the login.</summary>
    public string CredentialCli { get; } = credentialCli ?? throw new ArgumentNullException(nameof(credentialCli));

    /// <summary>Gets the GitHub CLI that runs every other command.</summary>
    public string Cli { get; } = cli ?? throw new ArgumentNullException(nameof(cli));

    /// <summary>Gets the file that starts the bridge, or <see langword="null"/>.</summary>
    public string? Shim { get; } = shim;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsHost(Host) => "host must be a lower-case host name, such as github.com.",
        _ when !IsPath(CredentialCli) => "credentialCli must be an absolute path or start with ~/.",
        _ when !IsPath(Cli) => "cli must be an absolute path or start with ~/.",
        _ when Shim is not null && !IsPath(Shim) => "shim must be an absolute path or start with ~/.",
        _ => null,
    };

    private static bool IsHost(string value) =>
        value.Contains('.', StringComparison.Ordinal)
        && !value.StartsWith('.', StringComparison.Ordinal)
        && DeclarationRules.IsName(value, ".-")
        && !value.Any(char.IsAsciiLetterUpper);

    private static bool IsPath(string value) => DeclarationRules.IsText(value) && (value.StartsWith('/', StringComparison.Ordinal) || value.StartsWith("~/", StringComparison.Ordinal));
}
