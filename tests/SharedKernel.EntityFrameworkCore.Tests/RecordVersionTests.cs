using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests which changes mark the version of a record that the model declares, and by how much.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class RecordVersionTests
{
    private readonly InMemoryDatabaseRoot store = new();

    [Theory]
    [InlineData(FolderChange.Root)]
    [InlineData(FolderChange.OwnedInSameTable)]
    [InlineData(FolderChange.OwnedInOtherTable)]
    [InlineData(FolderChange.Part)]
    [InlineData(FolderChange.NestedPart)]
    [InlineData(FolderChange.DeclaredPart)]
    [InlineData(FolderChange.AddedPart)]
    [InlineData(FolderChange.DeletedPart)]
    [InlineData(FolderChange.Several)]
    public async Task A_save_that_changes_a_record_raises_its_version_by_one(FolderChange change)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        folder.Apply(change);

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(1);
        await using var reader = RecordVersionDbContext.Create(store);
        var storedVersion = await reader.ReadVersion(id, ct);
        storedVersion.ShouldBe(1);
    }

    [Fact]
    public async Task Every_save_raises_the_version_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);

        // Act
        folder.Apply(FolderChange.Part);
        await context.SaveChangesAsync(ct);
        folder.Apply(FolderChange.OwnedInOtherTable);
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(2);
    }

    [Fact]
    public async Task A_synchronous_save_raises_the_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        folder.Apply(FolderChange.Part);

        // Act
        _ = SynchronousSave.Run(context);

        // Assert
        folder.Version.ShouldBe(1);
    }

    [Fact]
    public async Task A_save_without_changes_keeps_the_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(0);
    }

    [Fact]
    public async Task A_context_without_versioned_records_saves_its_changes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = new UniqueRuleDbContext(
            new DbContextOptionsBuilder<UniqueRuleDbContext>().UseInMemoryDatabase(nameof(UniqueRuleDbContext), store).UseRecordVersions().Options);
        context.Members.Add(new UniqueRuleMember { Email = "one@example.com" });

        // Act
        var written = await context.SaveChangesAsync(ct);

        // Assert
        written.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_record_keeps_the_version_it_starts_with()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;

        // Act
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);

        // Assert
        await using var reader = RecordVersionDbContext.Create(store);
        var storedVersion = await reader.ReadVersion(id, ct);
        storedVersion.ShouldBe(0);
    }

    [Fact]
    public async Task Deleting_a_record_with_its_parts_needs_no_new_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        context.Remove(folder);

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(0);
        await using var reader = RecordVersionDbContext.Create(store);
        var folders = await reader.Folders.CountAsync(ct);
        folders.ShouldBe(0);
    }

    [Fact]
    public async Task A_part_that_moves_raises_the_version_of_both_records()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var sourceId = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        var targetId = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var source = await context.Load(sourceId, ct);
        var target = await context.Load(targetId, ct);

        // Act
        source.Pages[0].FolderId = target.Id;
        await context.SaveChangesAsync(ct);

        // Assert
        source.Version.ShouldBe(1);
        target.Version.ShouldBe(1);
    }

    [Fact]
    public async Task A_declared_part_that_leaves_raises_the_version_of_the_record()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);

        // Act
        folder.Attachments[0].FolderId = null;
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(1);
    }

    [Fact]
    public async Task An_entity_that_is_no_part_keeps_the_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        context.AddRange(
            new RecordVersionDbContext.Bookmark { FolderId = id },
            new RecordVersionDbContext.Summary { FolderId = id },
            new RecordVersionDbContext.Remark { FolderId = id },
            new RecordVersionDbContext.Extract { FolderId = id },
            new RecordVersionDbContext.Shelf());

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(0);
    }

    [Fact]
    public async Task A_changed_part_whose_record_is_not_tracked_fails_the_save()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        _ = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var page = await context.Set<RecordVersionDbContext.Page>().SingleAsync(ct);
        page.Text = "changed";

        // Act
        var save = async () => await context.SaveChangesAsync(ct);
        var thrown = await save.ShouldThrow<InvalidOperationException>();

        // Assert
        thrown.Message.ShouldContain("Page", StringComparison.Ordinal);
        thrown.Message.ShouldContain("Folder", StringComparison.Ordinal);
        thrown.Message.ShouldContain("does not track", StringComparison.Ordinal);
        await using var reader = RecordVersionDbContext.Create(store);
        var storedText = await reader.Set<RecordVersionDbContext.Page>().Select(stored => stored.Text).SingleAsync(ct);
        storedText.ShouldBe("text");
    }

    [Fact]
    public async Task A_save_that_is_repeated_after_a_failure_raises_the_version_by_one()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        folder.Apply(FolderChange.Part);
        var duplicate = context.Entry(new RecordVersionDbContext.Shelf());
        await using (var other = RecordVersionDbContext.Create(store))
        {
            other.Add(new RecordVersionDbContext.Shelf { Id = duplicate.Entity.Id });
            await other.SaveChangesAsync(ct);
        }

        duplicate.State = EntityState.Added;
        var failing = async () => await context.SaveChangesAsync(ct);
        _ = await failing.ShouldThrow<ArgumentException>();
        duplicate.State = EntityState.Detached;

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(1);
    }

    [Fact]
    public async Task Requiring_a_record_to_be_unchanged_keeps_its_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);

        // Act
        context.Entry(folder).RequireUnchanged();
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(0);
    }

    [Fact]
    public async Task A_required_record_that_the_save_also_changes_gets_a_new_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);
        context.Entry(folder).RequireUnchanged();
        folder.Apply(FolderChange.Part);

        // Act
        await context.SaveChangesAsync(ct);

        // Assert
        folder.Version.ShouldBe(1);
    }

    [Fact]
    public async Task Marking_a_record_as_changed_counts_once_with_the_other_changes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var folder = await context.Load(id, ct);

        // Act
        context.Entry(folder).MarkRecordChanged();
        await context.SaveChangesAsync(ct);
        var alone = folder.Version;
        context.Entry(folder).MarkRecordChanged();
        context.Entry(folder).MarkRecordChanged();
        folder.Apply(FolderChange.Several);
        await context.SaveChangesAsync(ct);

        // Assert
        alone.ShouldBe(1);
        folder.Version.ShouldBe(2);
    }

    [Fact]
    public async Task Marking_a_new_or_deleted_record_as_changed_keeps_its_version()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await FolderChanges.Seed(RecordVersionDbContext.Create(store), ct);
        await using var context = RecordVersionDbContext.Create(store);
        var deleted = await context.Load(id, ct);
        context.Remove(deleted);
        var added = new RecordVersionDbContext.Folder();
        context.Add(added);

        // Act
        context.Entry(deleted).MarkRecordChanged();
        context.Entry(added).MarkRecordChanged();
        await context.SaveChangesAsync(ct);

        // Assert
        added.Version.ShouldBe(0);
        deleted.Version.ShouldBe(0);
    }

    [Fact]
    public void An_entry_that_is_not_tracked_is_rejected()
    {
        // Arrange
        using var context = RecordVersionDbContext.Create(store);
        var detached = context.Entry(new RecordVersionDbContext.Folder());
        var require = () => detached.RequireUnchanged();
        var mark = () => detached.MarkRecordChanged();

        // Act
        var requireError = require.ShouldThrow<InvalidOperationException>();
        var markError = mark.ShouldThrow<InvalidOperationException>();

        // Assert
        requireError.Message.ShouldContain("not tracked", StringComparison.Ordinal);
        markError.Message.ShouldContain("not tracked", StringComparison.Ordinal);
        detached.State.ShouldBe(EntityState.Detached);
    }

    [Fact]
    public void An_entity_without_a_record_version_is_rejected()
    {
        // Arrange
        using var context = RecordVersionDbContext.Create(store);
        var page = context.Add(new RecordVersionDbContext.Page());
        var require = () => page.RequireUnchanged();
        var mark = () => page.MarkRecordChanged();

        // Act
        var requireError = require.ShouldThrow<InvalidOperationException>();
        var markError = mark.ShouldThrow<InvalidOperationException>();

        // Assert
        requireError.Message.ShouldContain("Page has no record version", StringComparison.Ordinal);
        markError.Message.ShouldContain("Page has no record version", StringComparison.Ordinal);
    }

    [Fact]
    public void The_version_is_a_concurrency_token()
    {
        // Arrange
        using var context = RecordVersionDbContext.Create(store);

        // Act
        var version = context.Entry(new RecordVersionDbContext.Folder()).Property(folder => folder.Version).Metadata;

        // Assert
        version.IsConcurrencyToken.ShouldBeTrue();
    }

    [Fact]
    public void Null_arguments_are_rejected()
    {
        // Arrange
        Action[] calls =
        [
            () => RecordVersionBuilderExtensions.IsRecordVersion(null!),
            () => RecordVersionBuilderExtensions.RaisesRecordVersion<Microsoft.EntityFrameworkCore.Metadata.Builders.ReferenceCollectionBuilder>(null!),
            () => RecordVersionOptionsExtensions.UseRecordVersions<DbContextOptionsBuilder>(null!),
            () => RecordVersionEntryExtensions.RequireUnchanged(null!),
            () => RecordVersionEntryExtensions.MarkRecordChanged(null!),
        ];

        // Act & Assert
        foreach (var call in calls)
        {
            call.ShouldThrow<ArgumentNullException>();
        }
    }
}
