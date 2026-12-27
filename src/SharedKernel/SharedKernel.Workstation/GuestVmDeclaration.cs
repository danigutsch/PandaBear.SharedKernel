namespace SharedKernel.Workstation;

/// <summary>A virtual machine whose network leaves the host only through a proxy with a list of allowed domains.</summary>
/// <param name="Provider">What runs the guest. Only <c>incus</c> exists.</param>
/// <param name="Name">The name of the guest, which also names its proxy.</param>
/// <param name="Cpus">The number of processors.</param>
/// <param name="Memory">The memory, such as <c>8GiB</c>.</param>
/// <param name="Storage">Where the disks of the guest are.</param>
/// <param name="Network">The bridge between the host and the guest.</param>
/// <param name="Proxy">What the guest can reach.</param>
/// <param name="Guest">The system in the guest.</param>
/// <param name="Access">Where the host keeps what it needs to log in.</param>
/// <param name="Token">The token that is delivered into the guest, or <see langword="null"/>.</param>
/// <param name="Incus">What only Incus needs.</param>
internal sealed record GuestVmDeclaration(
    string Provider,
    string Name,
    int Cpus,
    string Memory,
    GuestStorageSettings Storage,
    GuestNetworkSettings Network,
    GuestProxySettings Proxy,
    GuestSystemSettings Guest,
    GuestAccessSettings Access,
    GuestTokenSettings? Token = null,
    IncusSettings? Incus = null)
{
    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (Provider == IncusSettings.Provider, $"provider must be {IncusSettings.Provider}, because there is no other provider."),
        (GuestForm.IsIdentifier(Name), "name must be at most 31 lowercase letters, digits, and hyphens, and start with a letter."),
        (Cpus is >= 1 and <= 256, "cpus must be between 1 and 256."),
        (GuestForm.IsSize(Memory), "memory must be a whole number of gibibytes, such as 8GiB."),
        (Incus is not null, $"incus is missing, which the provider {IncusSettings.Provider} needs."))
        ?? GuestForm.Within("storage", Storage.Problem)
        ?? GuestForm.Within("network", Network.Problem)
        ?? GuestForm.Within("proxy", Proxy.Problem)
        ?? GuestForm.Within("guest", Guest.Problem)
        ?? GuestForm.Within("access", Access.Problem)
        ?? GuestForm.Within("token", Token?.Problem)
        ?? GuestForm.Within("incus", Incus!.Problem);

    /// <summary>Gets the files of the repository that the guest is made from.</summary>
    public IEnumerable<string> Sources =>
        [Guest.CloudInit, .. Guest.Includes.Select(static include => include.Source), .. Proxy.DomainFiles.Select(static file => file.File)];
}
