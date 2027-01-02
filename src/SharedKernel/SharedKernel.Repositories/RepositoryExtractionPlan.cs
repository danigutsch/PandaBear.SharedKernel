namespace SharedKernel.Repositories;

/// <summary>What an extraction keeps of a repository.</summary>
/// <param name="SourceRevision">The commit that is checked out.</param>
/// <param name="Paths">The kept directories, which end in <c>/</c>, and files, in ordinal order.</param>
/// <param name="EarlierPaths">The names that the kept files had before they moved to <paramref name="Paths"/>, in ordinal order. The whole history of each name is kept.</param>
/// <param name="ReusedPaths">Earlier names that another file also has or had. They are not kept, because that would keep the other file too, so the history of the moved file starts at its move.</param>
public sealed record RepositoryExtractionPlan(
    string SourceRevision, IReadOnlyList<string> Paths, IReadOnlyList<string> EarlierPaths, IReadOnlyList<string> ReusedPaths);
