namespace SharedKernel.Workstation;

/// <summary>The JSON shape of <c>.config/sharedkernel-workstation.json</c>. Every section is optional.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="UserUnits">The systemd user units.</param>
/// <param name="AcPower">The Windows timeouts on mains power.</param>
/// <param name="HyperVFirewall">The Hyper-V firewall rules.</param>
/// <param name="Ufw">The ufw rules.</param>
/// <param name="LibvirtNetworks">The libvirt networks.</param>
/// <param name="PodmanPrune">What <c>podman prune</c> removes.</param>
/// <param name="GitHubCliBridge">The programs of the GitHub CLI bridge.</param>
internal sealed record WorkstationDocument(
    int Version,
    UserUnitsDeclaration? UserUnits = null,
    AcPowerDeclaration? AcPower = null,
    HyperVFirewallDeclaration? HyperVFirewall = null,
    UfwDeclaration? Ufw = null,
    LibvirtNetworksDeclaration? LibvirtNetworks = null,
    PodmanPruneDeclaration? PodmanPrune = null,
    GitHubCliBridgeDeclaration? GitHubCliBridge = null);
