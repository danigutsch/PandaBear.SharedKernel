namespace SharedKernel.Workstation;

/// <summary>What the guest can reach: the port 443 of the allowed domains, through a proxy on the host.</summary>
/// <param name="Port">The port of the proxy.</param>
/// <param name="AllowedDomains">The domains, such as <c>packages.example.org</c> or <c>*.cdn.example.org</c>.</param>
/// <param name="DomainFiles">The files of the repository with further domains.</param>
internal sealed record GuestProxySettings(int Port, IReadOnlyList<string> AllowedDomains, IReadOnlyList<GuestDomainFile>? DomainFiles = null)
{
    /// <summary>Gets the files of the repository with further domains.</summary>
    public IReadOnlyList<GuestDomainFile> DomainFiles { get; } = DomainFiles ?? [];

    /// <summary>Gets why the settings are invalid, or <see langword="null"/>.</summary>
    public string? Problem => GuestForm.First(
        (Port is >= 1024 and <= 65535, "port must be between 1024 and 65535."),
        (AllowedDomains.Count + DomainFiles.Count > 0, "allowedDomains must name at least one domain, or domainFiles a file."))
        ?? DeclarationRules.Entries(AllowedDomains, "allowedDomains", "a domain name, optionally with *. before it", GuestForm.IsDomain)
        ?? DomainFiles.Select(static (file, index) => GuestForm.Within($"domainFiles[{index}]", file is null ? "file must be there." : file.Problem))
            .FirstOrDefault(static problem => problem is not null);
}
