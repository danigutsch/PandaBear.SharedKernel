namespace SharedKernel.Repositories;

/// <summary>
/// A catalog file that an analyzer reads as an additional file, and the projects that must receive it.
/// </summary>
/// <param name="FileName">The file name of the catalog, such as <c>ServiceBoundaries.txt</c>.</param>
/// <param name="Projects">Path patterns of the tracked project files that must receive the catalog through an <c>AdditionalFiles</c> item.</param>
internal sealed record AnalyzerCatalogRequirement(string FileName, string[] Projects);
