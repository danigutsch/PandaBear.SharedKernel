namespace SharedKernel.Packages;

/// <summary>A PowerShell module that the account needs in at least one version.</summary>
/// <param name="Name">The module name, such as <c>Pester</c>.</param>
/// <param name="MinimumVersion">The oldest accepted version, with two to four numbers.</param>
/// <param name="Repository">The registered PowerShell repository that the module is installed from, such as <c>PSGallery</c>.</param>
internal sealed record PowerShellModule(string Name, string MinimumVersion, string Repository);
