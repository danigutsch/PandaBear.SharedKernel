namespace SharedKernel.Inventory.Tool;

/// <summary>Versioned apt archive lock supplied by the site operator.</summary>
/// <param name="SchemaVersion">Lock format version.</param>
/// <param name="Distribution">Target distribution identifier.</param>
/// <param name="Suite">Ubuntu release codename.</param>
/// <param name="Architecture">Native Debian architecture on the target.</param>
/// <param name="Packages">Explicit deployment runtime packages.</param>
/// <param name="Archives">Authenticated dependency closure available on the target.</param>
internal sealed record HostPackageLock(int SchemaVersion, string Distribution, string Suite, string Architecture, string[] Packages, HostPackageArchive[] Archives);
