using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>The validated declaration of everything that a host needs besides its packages.</summary>
/// <param name="AptSources">The vendor apt repositories.</param>
/// <param name="FlatpakRemotes">The system Flatpak remotes.</param>
/// <param name="AptPrerequisites">The apt packages that provide package managers.</param>
/// <param name="AptDownloads">The pinned files that satisfy declared apt packages.</param>
/// <param name="SnapConnections">The snap connections.</param>
/// <param name="MiseTools">The tools that mise selects for the account.</param>
/// <param name="Homebrew">How Homebrew is used, or <see langword="null"/> when the declaration does not say it.</param>
/// <param name="PowerShellModules">The PowerShell modules of the account.</param>
/// <param name="Nix">The Nix release, or <see langword="null"/> when it is not declared.</param>
internal sealed record PackageSetupDeclaration(
    IReadOnlyList<AptSource> AptSources,
    IReadOnlyList<FlatpakRemote> FlatpakRemotes,
    IReadOnlyList<PackageRequirement> AptPrerequisites,
    IReadOnlyList<AptDownload> AptDownloads,
    IReadOnlyList<SnapConnection> SnapConnections,
    IReadOnlyList<MiseTool> MiseTools,
    HomebrewDocument? Homebrew,
    IReadOnlyList<PowerShellModule> PowerShellModules,
    NixDaemonDeclaration? Nix)
{
    /// <summary>Gets the commands that prepare what no package manager installs.</summary>
    public IReadOnlyList<SetupCommand> Commands { get; init; } = [];

    /// <summary>Gets the files of the repository that elevated steps install or run. Some of them can be missing.</summary>
    public IEnumerable<RepositoryPath> RepositoryFiles =>
        [.. AptSources.Select(static source => RepositoryPath.Parse(source.KeyFile)), .. Nix?.LocalArchive is { } archive ? [archive] : Array.Empty<RepositoryPath>()];
}
