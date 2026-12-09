namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A synthetic site: the declaration and catalogs that the generators read, and the exact files that the legacy scripts wrote for them.</summary>
/// <param name="Name">The site's name.</param>
/// <param name="Person">A declared member of the profile group.</param>
/// <param name="Second">Another declared person.</param>
/// <param name="Files">The input files by repository-relative path.</param>
/// <param name="Expected">The exact expected output files by repository-relative path.</param>
internal sealed record SyntheticSite(string Name, string Person, string Second, IReadOnlyDictionary<string, string> Files, IReadOnlyDictionary<string, string> Expected);
