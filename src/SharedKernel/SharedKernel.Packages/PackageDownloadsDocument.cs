namespace SharedKernel.Packages;

/// <summary>The <c>downloads</c> section of <c>.config/sharedkernel-packages.json</c>: pinned files that satisfy declared packages.</summary>
/// <param name="Apt">Optional. Debian package files.</param>
internal sealed record PackageDownloadsDocument(AptDownload[]? Apt = null);
