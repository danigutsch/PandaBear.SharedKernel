namespace SharedKernel.Inventory.Tool;

/// <summary>One authenticated binary archive staged on the target.</summary>
/// <param name="FileName">Staged .deb basename.</param>
/// <param name="Name">Native binary package name.</param>
/// <param name="Version">Exact upstream version.</param>
/// <param name="Architecture">Package architecture, or all.</param>
/// <param name="Checksum">SHA-256 digest prefixed by its algorithm.</param>
internal sealed record HostPackageArchive(string FileName, string Name, string Version, string Architecture, string Checksum);
