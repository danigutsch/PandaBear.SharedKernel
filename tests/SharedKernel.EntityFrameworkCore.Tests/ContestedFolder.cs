using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A folder stored in PostgreSQL and two contexts that can both load it, to let two saves overlap.</summary>
internal sealed class ContestedFolder : IAsyncDisposable
{
    private readonly NpgsqlDataSource dataSource;

    private ContestedFolder(NpgsqlDataSource dataSource, Guid id)
    {
        this.dataSource = dataSource;
        Id = id;
        First = RecordVersionDbContext.Create(dataSource);
        Second = RecordVersionDbContext.Create(dataSource);
    }

    /// <summary>Gets the key of the stored folder.</summary>
    public Guid Id { get; }

    /// <summary>Gets the first context, which has loaded nothing yet.</summary>
    public RecordVersionDbContext First { get; }

    /// <summary>Gets the second context, which has loaded nothing yet.</summary>
    public RecordVersionDbContext Second { get; }

    /// <summary>Stores a folder that has every kind of part.</summary>
    /// <param name="dataSource">The data source of the database.</param>
    /// <param name="ct">Cancels the save.</param>
    public static async Task<ContestedFolder> Seeded(NpgsqlDataSource dataSource, CancellationToken ct) =>
        new(dataSource, await FolderChanges.Seed(RecordVersionDbContext.Create(dataSource), ct));

    /// <summary>Reads the version of the stored folder through a new context.</summary>
    /// <param name="ct">Cancels the read.</param>
    public async Task<long> ReadStoredVersion(CancellationToken ct)
    {
        await using var reader = RecordVersionDbContext.Create(dataSource);
        return await reader.ReadVersion(Id, ct);
    }

    /// <summary>Counts the stored folders through a new context.</summary>
    /// <param name="ct">Cancels the read.</param>
    public async Task<int> CountFolders(CancellationToken ct)
    {
        await using var reader = RecordVersionDbContext.Create(dataSource);
        return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(reader.Folders, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await First.DisposeAsync();
        await Second.DisposeAsync();
    }
}
