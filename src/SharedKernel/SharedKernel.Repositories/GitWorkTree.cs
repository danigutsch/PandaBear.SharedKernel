namespace SharedKernel.Repositories;

/// <summary>The files that a Git command works on.</summary>
/// <param name="Directory">The directory with the files.</param>
/// <param name="Index">The file with the index.</param>
internal sealed record GitWorkTree(string Directory, string Index)
{
    /// <summary>Gets the commit or tree whose attributes count, such as those for line endings. Attributes in the directory never do.</summary>
    internal string? Attributes { get; init; }
}
