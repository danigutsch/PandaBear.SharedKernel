namespace SharedKernel.Packages;

/// <summary>The <c>nix</c> section of <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Release">The upstream release, such as <c>2.30.0</c>.</param>
/// <param name="ArchiveSha256">The SHA-256 of the release archive for Linux x64.</param>
/// <param name="InstallerSha256">The SHA-256 of the <c>install</c> script in that archive.</param>
/// <param name="ExperimentalFeatures">Optional. The experimental features that the system configuration enables.</param>
/// <param name="StateName">Optional. The name in the paths of the saved configuration and the lock.</param>
/// <param name="ArchiveDirectory">Optional. The directory, relative to the repository root, that can hold the release archive.</param>
internal sealed record NixDocument(
    string Release,
    string ArchiveSha256,
    string InstallerSha256,
    string[]? ExperimentalFeatures = null,
    string? StateName = null,
    string? ArchiveDirectory = null);
