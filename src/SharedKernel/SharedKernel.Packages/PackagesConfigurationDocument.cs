namespace SharedKernel.Packages;

/// <summary>The consumer policy in <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Packages">
/// The declared packages by package manager ID (<c>apt</c>, <c>cargo</c>, <c>npm</c>, <c>flatpak</c>, <c>snap</c>, <c>brew</c>, <c>winget</c>). Each entry is a
/// package name, or <c>name=version</c> to require exactly that version, which WinGet does not support.
/// </param>
/// <param name="MinimumReleaseAgeDays">
/// Optional. How many days a release must have been public before <c>updates</c> allows it; 0 to 3650. Absent means
/// that <c>updates</c> needs <c>--minimum-release-age-days</c>.
/// </param>
/// <param name="Installation">Optional. How <c>apply</c> installs packages.</param>
/// <param name="Sources">Optional. The vendor repositories and remotes that packages come from.</param>
/// <param name="Prerequisites">Optional. The packages that provide package managers.</param>
/// <param name="Downloads">Optional. The pinned files that satisfy declared packages.</param>
/// <param name="SnapConnections">Optional. The snap connections.</param>
/// <param name="Mise">Optional. The tools that mise selects for the account.</param>
/// <param name="Brew">Optional. How Homebrew is used.</param>
/// <param name="PowershellModules">Optional. The PowerShell modules of the account.</param>
/// <param name="Nix">Optional. The Nix release that runs in multi-user daemon mode.</param>
/// <param name="Setup">Optional. The commands that prepare what no package manager installs.</param>
internal sealed record PackagesConfigurationDocument(
    int Version,
    Dictionary<string, string[]> Packages,
    int? MinimumReleaseAgeDays = null,
    PackageInstallationDocument? Installation = null,
    PackageSourcesDocument? Sources = null,
    PackagePrerequisitesDocument? Prerequisites = null,
    PackageDownloadsDocument? Downloads = null,
    SnapConnection[]? SnapConnections = null,
    MiseDocument? Mise = null,
    HomebrewDocument? Brew = null,
    PowerShellModule[]? PowershellModules = null,
    NixDocument? Nix = null,
    PackageSetupDocument? Setup = null);
