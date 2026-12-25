namespace SharedKernel.Packages;

/// <summary>The <c>installation</c> section of <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Npm">Optional. <c>npm</c> (the default) or <c>mise</c>.</param>
/// <param name="FlatpakRemote">Optional. The system Flatpak remote; <c>flathub</c> by default.</param>
/// <param name="AptWithoutRecommends">Optional. Apt packages installed without their recommended packages.</param>
/// <param name="SearchPaths">Optional. Directories below the home directory that are searched for programs before <c>PATH</c>.</param>
internal sealed record PackageInstallationDocument(
    string? Npm = null,
    string? FlatpakRemote = null,
    string[]? AptWithoutRecommends = null,
    string[]? SearchPaths = null);
