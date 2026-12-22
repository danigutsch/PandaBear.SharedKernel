using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests on a real PostgreSQL server that the second of two overlapping saves of one record fails with a concurrency conflict.</summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
public sealed class PostgreSqlRecordVersionTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private static readonly NpgsqlConstraintViolationParser Parser = new();

    private PostgreSqlTestDatabaseLease? database;
    private NpgsqlDataSource? dataSource;

    private NpgsqlDataSource DataSource => dataSource ?? throw new InvalidOperationException("The database is not initialized.");

    /// <summary>Leases an isolated database and creates the schema.</summary>
    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        database = await fixture.CreateIsolatedDatabase(ct);
        dataSource = database.CreateDataSource(nameof(PostgreSqlRecordVersionTests));
        await using var context = RecordVersionDbContext.Create(DataSource);
        await context.Database.EnsureCreatedAsync(ct);
    }

    /// <summary>Releases the data source and the database.</summary>
    public async ValueTask DisposeAsync()
    {
        if (dataSource is not null)
        {
            await dataSource.DisposeAsync();
        }

        if (database is not null)
        {
            await database.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(FolderChange.Root)]
    [InlineData(FolderChange.ComplexProperty)]
    [InlineData(FolderChange.ComplexCollection)]
    [InlineData(FolderChange.OwnedInSameTable)]
    [InlineData(FolderChange.OwnedInOtherTable)]
    [InlineData(FolderChange.Part)]
    [InlineData(FolderChange.NestedPart)]
    [InlineData(FolderChange.DeclaredPart)]
    [InlineData(FolderChange.AddedPart)]
    [InlineData(FolderChange.DeletedPart)]
    [InlineData(FolderChange.Several)]
    public async Task A_change_of_another_part_while_the_record_changes_is_a_conflict(FolderChange change)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        var firstFolder = await first.Load(id, ct);
        firstFolder.Apply(change);
        var secondFolder = await second.Load(id, ct);
        secondFolder.Apply(FolderChange.DeclaredPart);

        // Act
        var thrown = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        thrown.InnerException.ShouldBeOfType<DbUpdateConcurrencyException>();
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var storedVersion = await reader.ReadVersion(id, ct);
        storedVersion.ShouldBe(1);
    }

    [Fact]
    public async Task A_save_that_requires_a_record_to_be_unchanged_fails_when_a_part_of_it_changes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        var firstFolder = await first.Load(id, ct);
        firstFolder.Apply(FolderChange.Part);
        second.Entry(await second.Load(id, ct)).RequireUnchanged();
        second.Add(new RecordVersionDbContext.Shelf());

        // Act
        _ = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var storedVersion = await reader.ReadVersion(id, ct);
        storedVersion.ShouldBe(1);
        var shelves = await reader.Set<RecordVersionDbContext.Shelf>().CountAsync(ct);
        shelves.ShouldBe(0);
    }

    [Fact]
    public async Task Two_saves_that_require_the_same_record_to_be_unchanged_both_succeed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        first.Entry(await first.Load(id, ct)).RequireUnchanged();
        second.Entry(await second.Load(id, ct)).RequireUnchanged();

        // Act
        await first.SaveChangesTranslatingConflicts(Parser, ct);
        await second.SaveChangesTranslatingConflicts(Parser, ct);

        // Assert
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var storedVersion = await reader.ReadVersion(id, ct);
        storedVersion.ShouldBe(0);
    }

    [Fact]
    public async Task Deleting_a_record_that_changed_since_it_was_read_is_a_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        var firstFolder = await first.Load(id, ct);
        firstFolder.Apply(FolderChange.Root);
        second.Remove(await second.Load(id, ct));

        // Act
        _ = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var folders = await reader.Folders.CountAsync(ct);
        folders.ShouldBe(1);
    }

    [Theory]
    [InlineData(FolderChange.AddedPart)]
    [InlineData(FolderChange.NestedPart)]
    public async Task Changing_a_record_that_was_deleted_since_it_was_read_is_a_conflict(FolderChange change)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        first.Remove(await first.Load(id, ct));
        var secondFolder = await second.Load(id, ct);
        secondFolder.Apply(change);

        // Act
        _ = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var folders = await reader.Folders.CountAsync(ct);
        folders.ShouldBe(0);
    }

    [Fact]
    public async Task A_reference_to_a_record_that_was_deleted_since_it_was_read_is_a_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        first.Remove(await first.Load(id, ct));
        second.Add(new RecordVersionDbContext.Bookmark { FolderId = id });

        // Act
        var thrown = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        thrown.InnerException.ShouldBeOfType<DbUpdateException>().InnerException.ShouldBeOfType<PostgresException>()
            .SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task Deleting_a_record_that_was_referenced_since_it_was_read_is_a_conflict()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(DataSource), ct);
        await using var first = RecordVersionDbContext.Create(DataSource);
        await using var second = RecordVersionDbContext.Create(DataSource);
        first.Add(new RecordVersionDbContext.Bookmark { FolderId = id });
        second.Remove(await second.Load(id, ct));

        // Act
        var thrown = await OverlappingSaves.ExpectConflict(DataSource, first, second, Parser, ct);

        // Assert
        thrown.InnerException.ShouldBeOfType<DbUpdateException>().InnerException.ShouldBeOfType<PostgresException>()
            .ConstraintName.ShouldBe("FK_Bookmark_Folders_FolderId");
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var folders = await reader.Folders.CountAsync(ct);
        folders.ShouldBe(1);
    }

    [Fact]
    public async Task A_reference_to_a_missing_row_without_a_version_propagates_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = RecordVersionDbContext.Create(DataSource);
        context.Add(new RecordVersionDbContext.Folder { ShelfId = Guid.CreateVersion7() });

        // Act
        var save = async () => await context.SaveChangesTranslatingConflicts(Parser, ct);
        var thrown = await save.ShouldThrow<DbUpdateException>();

        // Assert
        thrown.InnerException.ShouldBeOfType<PostgresException>().ConstraintName.ShouldBe("FK_Folders_Shelf_ShelfId");
    }

    [Fact]
    public async Task A_save_that_translates_only_unique_violations_leaves_a_lost_reference_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = RecordVersionDbContext.Create(DataSource);
        context.Add(new RecordVersionDbContext.Bookmark { FolderId = Guid.CreateVersion7() });

        // Act
        var save = async () => await context.SaveChangesTranslatingUniqueViolations(Parser, ct);
        var thrown = await save.ShouldThrow<DbUpdateException>();

        // Assert
        thrown.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task A_context_that_does_not_raise_the_declared_versions_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = RecordVersionDbContext.CreateWithoutRecordVersions(DataSource);
        context.Add(new RecordVersionDbContext.Folder());

        // Act
        var save = async () => await context.SaveChangesTranslatingConflicts(Parser, ct);
        var thrown = await save.ShouldThrow<InvalidOperationException>();

        // Assert
        thrown.Message.ShouldContain("UseRecordVersions()", StringComparison.Ordinal);
        await using var reader = RecordVersionDbContext.Create(DataSource);
        var folders = await reader.Folders.CountAsync(ct);
        folders.ShouldBe(0);
    }
}
