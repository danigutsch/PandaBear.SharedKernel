namespace SharedKernel.Workstation;

/// <summary>The JSON shape of <c>.config/sharedkernel-workstation.json</c>. Every section is optional.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="UserUnits">The systemd user units.</param>
/// <param name="AcPower">The Windows timeouts on mains power.</param>
/// <param name="HyperVFirewall">The Hyper-V firewall rules.</param>
/// <param name="LoopbackOrder">Which address of <c>localhost</c> Windows prefers.</param>
/// <param name="DynamicPorts">The TCP ports that Windows gives to outgoing connections.</param>
/// <param name="Tailscale">How Tailscale runs on Windows.</param>
/// <param name="Fonts">The fonts that Windows registers for the account.</param>
/// <param name="WslBoot">The scheduled task that starts a WSL distribution with Windows.</param>
/// <param name="Ufw">The ufw rules.</param>
/// <param name="LanRoute">The local network that the host reaches on its own link.</param>
/// <param name="LibvirtNetworks">The libvirt networks.</param>
/// <param name="PodmanPrune">What <c>podman prune</c> removes.</param>
/// <param name="GitHubCliBridge">The programs of the GitHub CLI bridge.</param>
/// <param name="HomeFiles">The files and links of the home directory.</param>
/// <param name="SshClient">The files of the SSH client.</param>
/// <param name="AuthorizedKeys">How the managed entries of <c>authorized_keys</c> are marked.</param>
/// <param name="SshListener">The SSH server of the host.</param>
/// <param name="Engine">The container engine that other hosts reach through SSH.</param>
/// <param name="Wsl">The settings of the WSL distribution.</param>
/// <param name="SystemFiles">The files below <c>/etc</c>.</param>
/// <param name="PrivateFiles">Which values of a decrypted document go into which files.</param>
/// <param name="GitCredentials">Which values of a decrypted document Git keeps as credentials.</param>
/// <param name="Dconf">The dconf keys of the account.</param>
/// <param name="Account">The login shell and the groups of the account.</param>
/// <param name="SystemdDropIns">The drop-in files of units of the system manager.</param>
/// <param name="MarkerFiles">The empty files whose presence is a setting.</param>
/// <param name="CpuPackages">The microcode package for the processor.</param>
/// <param name="Documents">The encrypted files that have the documents of other sections.</param>
/// <param name="GuestVm">The virtual machine whose network leaves the host only through a proxy.</param>
/// <param name="Remote">The machine that another computer sets up through SSH.</param>
internal sealed record WorkstationDocument(
    int Version,
    UserUnitsDeclaration? UserUnits = null,
    AcPowerDeclaration? AcPower = null,
    HyperVFirewallDeclaration? HyperVFirewall = null,
    LoopbackOrderDeclaration? LoopbackOrder = null,
    DynamicPortsDeclaration? DynamicPorts = null,
    TailscaleDeclaration? Tailscale = null,
    FontsDeclaration? Fonts = null,
    WslBootDeclaration? WslBoot = null,
    UfwDeclaration? Ufw = null,
    LanRouteDeclaration? LanRoute = null,
    LibvirtNetworksDeclaration? LibvirtNetworks = null,
    PodmanPruneDeclaration? PodmanPrune = null,
    GitHubCliBridgeDeclaration? GitHubCliBridge = null,
    HomeFilesDeclaration? HomeFiles = null,
    SshClientDeclaration? SshClient = null,
    AuthorizedKeysDeclaration? AuthorizedKeys = null,
    SshListenerDeclaration? SshListener = null,
    EngineDeclaration? Engine = null,
    WslDeclaration? Wsl = null,
    SystemFilesDeclaration? SystemFiles = null,
    PrivateFilesDeclaration? PrivateFiles = null,
    GitCredentialsDeclaration? GitCredentials = null,
    DconfDeclaration? Dconf = null,
    AccountDeclaration? Account = null,
    SystemdDropInsDeclaration? SystemdDropIns = null,
    MarkerFilesDeclaration? MarkerFiles = null,
    CpuPackagesDeclaration? CpuPackages = null,
    DocumentsDeclaration? Documents = null,
    GuestVmDeclaration? GuestVm = null,
    RemoteDeclaration? Remote = null)
{
    /// <summary>Returns each section with the first problem of its declaration, or <see langword="null"/> for a section without one.</summary>
    public (string Section, string? Problem)[] Problems() =>
    [
        ("userUnits", UserUnits?.Problem),
        ("acPower", AcPower?.Problem),
        ("hyperVFirewall", HyperVFirewall?.Problem),
        ("loopbackOrder", LoopbackOrder?.Problem),
        ("dynamicPorts", DynamicPorts?.Problem),
        ("tailscale", Tailscale?.Problem),
        ("fonts", Fonts?.Problem),
        ("wslBoot", WslBoot?.Problem),
        ("ufw", Ufw?.Problem ?? Ufw?.GuestProblem(GuestVm?.Network?.Address)),
        ("lanRoute", LanRoute?.Problem),
        ("libvirtNetworks", LibvirtNetworks?.Problem),
        ("podmanPrune", PodmanPrune?.Problem),
        ("gitHubCliBridge", GitHubCliBridge?.Problem),
        ("homeFiles", HomeFiles?.Problem),
        ("sshClient", SshClient?.Problem),
        ("authorizedKeys", AuthorizedKeys?.Problem),
        ("sshListener", SshListener?.Problem),
        ("engine", Engine?.Problem),
        ("wsl", Wsl?.Problem),
        ("systemFiles", SystemFiles?.Problem),
        ("privateFiles", PrivateFiles?.Problem),
        ("gitCredentials", GitCredentials?.Problem),
        ("dconf", Dconf?.Problem),
        ("account", Account?.Problem),
        ("systemdDropIns", SystemdDropIns?.Problem),
        ("markerFiles", MarkerFiles?.Problem),
        ("cpuPackages", CpuPackages?.Problem),
        ("documents", Documents?.Problem),
        ("guestVm", GuestVm?.Problem),
        ("remote", Remote?.Problem),
    ];
}
