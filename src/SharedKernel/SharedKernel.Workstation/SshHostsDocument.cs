namespace SharedKernel.Workstation;

/// <summary>The JSON shape of the hosts of the SSH client.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Hosts">The hosts.</param>
internal sealed record SshHostsDocument(int Version, IReadOnlyList<SshHost> Hosts);
