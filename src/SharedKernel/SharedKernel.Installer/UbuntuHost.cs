namespace SharedKernel.Installer;

/// <summary>Site-supplied Ubuntu installer values.</summary>
/// <param name="diskSerial">Declared serial of the target disk.</param>
/// <param name="hostname">Host name to install.</param>
/// <param name="username">Initial account name.</param>
/// <param name="sshPublicKey">Authorized SSH public key.</param>
public sealed class UbuntuHost(string diskSerial, string hostname, string username, string sshPublicKey)
{
    /// <summary>Declared serial of the target disk.</summary>
    internal string DiskSerial { get; } = diskSerial;

    /// <summary>Host name to install.</summary>
    internal string Hostname { get; } = hostname;

    /// <summary>Initial account name.</summary>
    internal string Username { get; } = username;

    /// <summary>Authorized SSH public key.</summary>
    internal string SshPublicKey { get; } = sshPublicKey;
}
