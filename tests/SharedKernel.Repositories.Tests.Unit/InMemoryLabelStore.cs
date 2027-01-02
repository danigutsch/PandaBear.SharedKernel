using SharedKernel.Forge;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Keeps labels in memory in place of a forge.</summary>
internal sealed class InMemoryLabelStore(params RepositoryLabel[] labels) : IRepositoryLabelStore
{
    /// <summary>Gets the labels.</summary>
    public List<RepositoryLabel> Labels { get; } = [.. labels];

    /// <inheritdoc />
    public string Repository => "owner/name";

    /// <inheritdoc />
    public Task<IReadOnlyList<RepositoryLabel>> List(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RepositoryLabel>>([.. Labels]);

    /// <inheritdoc />
    public Task Create(RepositoryLabel label, CancellationToken cancellationToken)
    {
        Labels.Add(label);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task Update(string currentName, RepositoryLabel label, CancellationToken cancellationToken)
    {
        Labels[Labels.FindIndex(current => current.Name == currentName)] = label;
        return Task.CompletedTask;
    }
}
