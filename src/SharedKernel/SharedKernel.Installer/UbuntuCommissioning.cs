namespace SharedKernel.Installer;

/// <summary>Private per-installation input supplied by the operator.</summary>
/// <param name="confirmedDiskSerial">Disk serial independently observed for this installation.</param>
/// <param name="temporaryUnlock">Temporary disk unlock secret.</param>
/// <param name="passwordHash">Precomputed account password hash.</param>
public sealed class UbuntuCommissioning(string confirmedDiskSerial, string temporaryUnlock, string passwordHash)
{
    /// <summary>Disk serial independently observed for this installation.</summary>
    internal string ConfirmedDiskSerial { get; } = confirmedDiskSerial;

    /// <summary>Temporary disk unlock secret.</summary>
    internal string TemporaryUnlock { get; } = temporaryUnlock;

    /// <summary>Precomputed account password hash.</summary>
    internal string PasswordHash { get; } = passwordHash;
}
