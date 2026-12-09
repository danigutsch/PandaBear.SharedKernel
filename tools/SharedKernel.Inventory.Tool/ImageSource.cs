namespace SharedKernel.Inventory.Tool;

/// <summary>One declared place that holds image references.</summary>
/// <param name="Kind">The shape of the file.</param>
/// <param name="Path">The repository-relative file, or for a tree the directory.</param>
/// <param name="Name">The file name that a tree walk looks for, or <see langword="null"/>.</param>
/// <param name="Prefix">The variable name prefix of a variables file, or <see langword="null"/>.</param>
/// <param name="Suffix">The variable name suffix of a variables file.</param>
/// <param name="RepositoryKey">The key that holds the repository in a catalog.</param>
/// <param name="TagKey">The key that holds the tag, and after an <c>@</c> the digest, in a catalog.</param>
internal sealed record ImageSource(ImageSourceKind Kind, string Path, string? Name, string? Prefix, string Suffix = "image", string RepositoryKey = "repository", string TagKey = "tag");
