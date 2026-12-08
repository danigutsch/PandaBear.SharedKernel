namespace SharedKernel.Packages;

/// <summary>Identifies one archive from an authenticated Debian repository by filename, package metadata and digest.</summary>
/// <param name="FileName">The staged .deb basename.</param>
/// <param name="Name">The binary package name.</param>
/// <param name="Architecture">The Debian architecture, or all.</param>
/// <param name="Pin">The exact version and checksum from the trusted lock.</param>
public sealed record AptArchive(string FileName, PackageName Name, string Architecture, PackagePin Pin);
