namespace SharedKernel.Workstation;

/// <summary>The SSH server of the host, which systemd starts on demand for one account.</summary>
/// <param name="port">The TCP port, 1 to 65535.</param>
/// <param name="account">The account that may log in.</param>
/// <param name="hardening">
/// The settings of the server, as a path below the repository root. <c>{account}</c> and <c>{port}</c> in it get the declared values.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class SshListenerDeclaration(int port, string account, string hardening)
{
    /// <summary>Gets the TCP port.</summary>
    public int Port { get; } = port;

    /// <summary>Gets the account that may log in.</summary>
    public string Account { get; } = account ?? throw new ArgumentNullException(nameof(account));

    /// <summary>Gets the settings of the server, as a path below the repository root.</summary>
    public string Hardening { get; } = hardening ?? throw new ArgumentNullException(nameof(hardening));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Port is < 1 or > 65535 => "port must be 1 to 65535.",
        _ when !DeclarationRules.IsName(Account, "_-") => "account must be a login name made of ASCII letters, digits, _, and -.",
        _ when !DeclarationRules.IsRelativePath(Hardening) => "hardening must be a path below the repository root.",
        _ => null,
    };
}
