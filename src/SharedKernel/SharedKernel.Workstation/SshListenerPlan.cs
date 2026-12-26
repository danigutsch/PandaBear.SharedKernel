using System.Globalization;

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

    /// <summary>Returns the description of the only change.</summary>
    /// <param name="declaration">The listener.</param>
    public string Describe(SshListenerDeclaration declaration)
    {
        var units = Target switch
        {
            SshListenerTarget.Listening => string.Create(
                CultureInfo.InvariantCulture, $"check the settings of the SSH server and listen on port {declaration.Port} for {declaration.Account}"),
            SshListenerTarget.Off => $"turn the SSH listener off, because {declaration.Account} has no authorized key",
            _ => null,
        };
        string?[] parts = [.. Files.Select(static file => file.Description), NeedsReload ? "reload systemd" : null, units];
        return string.Join("; ", parts.OfType<string>());
    }
}
