namespace SharedKernel.Packages;

/// <summary>One pinned package file of the <c>downloads.apt</c> list that satisfies the apt entry <c>name=version</c>.</summary>
/// <param name="Name">The binary package name.</param>
/// <param name="Version">The exact package version.</param>
/// <param name="Architecture">The Debian architecture of the file, or <c>all</c>.</param>
/// <param name="Url">The HTTPS address of the file.</param>
/// <param name="Sha256">The SHA-256 of the file.</param>
internal sealed record AptDownload(string Name, string Version, string Architecture, string Url, string Sha256);
