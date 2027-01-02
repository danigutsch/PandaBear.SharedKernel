using SharedKernel.Forge;

namespace SharedKernel.Repositories;

/// <summary>The content of <c>repo-pack.json</c>.</summary>
/// <param name="Version">The version of the format, which is 1.</param>
/// <param name="Id">The name that messages show.</param>
/// <param name="Files">The files that the pack writes.</param>
internal sealed record RepositoryPackManifest(int Version, string Id, IReadOnlyList<RepositoryPackFile> Files)
{
    /// <summary>Gets the language that the repository must have, or <see langword="null"/> when any fits.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the values that the caller has to give.</summary>
    public IReadOnlyList<RepositoryPackValue> Values { get; init; } = [];

    /// <summary>Gets the issue labels that the configuration of the repository declares.</summary>
    public IReadOnlyList<RepositoryLabel> Labels { get; init; } = [];

    /// <summary>Gets the checks of the workflows of the pack that a repository on GitHub requires of every change.</summary>
    public IReadOnlyList<string> RequiredChecks { get; init; } = [];
}
