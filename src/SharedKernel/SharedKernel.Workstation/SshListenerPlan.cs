namespace SharedKernel.Workstation;

/// <summary>What an apply of the SSH listener does.</summary>
/// <param name="Hardening">The settings that the server must accept before a file is installed.</param>
/// <param name="Files">The files that differ.</param>
/// <param name="Accepted">What records that sshd accepted the files and the socket started with them.</param>
internal sealed record SshListenerPlan(ReadOnlyMemory<byte> Hardening, SshSystemFile[] Files, ReadOnlyMemory<byte> Accepted)
{
    /// <summary>Gets the units of the server and their states, or nothing without an installed server.</summary>
    public (string Name, SshUnitState State)[] Units { get; init; } = [];

    /// <summary>Gets whether systemd must read its files again.</summary>
    public bool NeedsReload { get; init; }

    /// <summary>Gets what the units should do.</summary>
    public SshListenerTarget Target { get; init; }

    /// <summary>Gets whether the server is installed.</summary>
    public bool HasServer => Units.Length > 0;
}
