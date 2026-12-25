namespace SharedKernel.Packages;

/// <summary>The <c>prerequisites</c> section of <c>.config/sharedkernel-packages.json</c>: packages that provide package managers.</summary>
/// <param name="Apt">Optional. Apt package names without versions.</param>
internal sealed record PackagePrerequisitesDocument(string[]? Apt = null);
