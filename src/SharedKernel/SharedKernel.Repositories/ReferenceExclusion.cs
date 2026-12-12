namespace SharedKernel.Repositories;

/// <summary>
/// Tracked files that <c>verify-references</c> does not scan, and why.
/// </summary>
/// <param name="Path">The path pattern of the files, matched against their repository-relative path.</param>
/// <param name="Reason">Why the files may hold issue or pull request references, in one line.</param>
internal sealed record ReferenceExclusion(string Path, string Reason);
