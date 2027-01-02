namespace SharedKernel.Repositories;

/// <summary>A file that a pack writes once.</summary>
/// <param name="Source">The template, relative to the directory of the pack.</param>
/// <param name="Path">The path in the new repository; <c>@@repositoryName@@</c> in it stands for the name of the repository.</param>
/// <param name="Forge"><c>github</c> or <c>forgejo</c> when only a repository on that forge gets the file.</param>
internal sealed record RepositoryPackFile(string Source, string Path, string? Forge = null);
