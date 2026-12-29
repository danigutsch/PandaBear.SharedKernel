namespace SharedKernel.Packages;

/// <summary>The <c>setup</c> section of <c>.config/sharedkernel-packages.json</c>.</summary>
/// <param name="Commands">Optional. The commands that prepare what no package manager installs.</param>
internal sealed record PackageSetupDocument(SetupCommand[]? Commands = null);
