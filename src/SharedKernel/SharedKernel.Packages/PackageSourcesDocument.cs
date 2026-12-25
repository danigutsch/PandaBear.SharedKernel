namespace SharedKernel.Packages;

/// <summary>The <c>sources</c> section of <c>.config/sharedkernel-packages.json</c>: where package managers find packages.</summary>
/// <param name="Apt">Optional. Vendor apt repositories.</param>
/// <param name="Flatpak">Optional. System Flatpak remotes.</param>
internal sealed record PackageSourcesDocument(AptSource[]? Apt = null, FlatpakRemote[]? Flatpak = null);
