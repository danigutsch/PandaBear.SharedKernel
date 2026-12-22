using Microsoft.EntityFrameworkCore.Storage;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A stored folder with every kind of part, loaded with its parts into a fresh in-memory context.</summary>
internal sealed class LoadedFolder : IAsyncDisposable
{
    private readonly InMemoryDatabaseRoot store;

    private LoadedFolder(InMemoryDatabaseRoot store, Guid id, RecordVersionDbContext context, RecordVersionDbContext.Folder folder)
    {
        this.store = store;
        Id = id;
        Context = context;
        Folder = folder;
    }

    /// <summary>Gets the key of the stored folder.</summary>
    public Guid Id { get; }

    /// <summary>Gets the context that tracks <see cref="Folder"/>.</summary>
    public RecordVersionDbContext Context { get; }

    /// <summary>Gets the tracked folder, still at the version it was stored with.</summary>
    public RecordVersionDbContext.Folder Folder { get; }

    /// <summary>Stores a folder and loads it into a second context.</summary>
    /// <param name="store">The in-memory database that holds the folder.</param>
    /// <param name="ct">Cancels the save and the load.</param>
    public static async Task<LoadedFolder> Seeded(InMemoryDatabaseRoot store, CancellationToken ct)
    {
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        return new LoadedFolder(store, id, context, folder);
    }

    /// <summary>Reads the version of the stored folder through a new context.</summary>
    /// <param name="ct">Cancels the read.</param>
    public async Task<long> ReadStoredVersion(CancellationToken ct)
    {
        await using var reader = RecordVersionDbContext.Create(store);
        return await reader.ReadVersion(Id, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await Context.DisposeAsync();
}
