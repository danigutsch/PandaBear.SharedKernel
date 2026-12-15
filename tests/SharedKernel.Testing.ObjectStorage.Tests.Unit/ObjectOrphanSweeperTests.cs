using SharedKernel.ObjectStorage;

namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>Tests the grace-period orphan sweep over an in-memory object store.</summary>
public sealed class ObjectOrphanSweeperTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Sweep_reports_orphans_and_missing_keys_without_deleting_when_deletion_is_off()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/kept.jpg", [1], "image/jpeg");
        store.Seed("media/orphan.jpg", [1], "image/jpeg");
        store.SetLastModified("media/orphan.jpg", Now.AddDays(-30));
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await sweeper.Sweep("media/", ["media/kept.jpg", "media/gone.jpg"], deleteOrphans: false, TimeSpan.Zero, ct);

        // Assert
        result.MissingObjectKeys.ShouldBe(["media/gone.jpg"]);
        result.OrphanObjectKeys.ShouldBe(["media/orphan.jpg"]);
        result.DeletedOrphanObjectKeys.ShouldBeEmpty();
        store.Deletes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sweep_deletes_only_orphans_older_than_the_grace_period()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/old.jpg", [1], "image/jpeg");
        store.Seed("media/fresh.jpg", [1], "image/jpeg");
        store.Seed("media/boundary.jpg", [1], "image/jpeg");
        store.SetLastModified("media/old.jpg", Now.AddDays(-2));
        store.SetLastModified("media/fresh.jpg", Now.AddHours(-1));
        store.SetLastModified("media/boundary.jpg", Now.AddDays(-1));
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await sweeper.Sweep("media/", [], deleteOrphans: true, TimeSpan.FromDays(1), ct);

        // Assert
        result.DeletedOrphanObjectKeys.ShouldBe(["media/boundary.jpg", "media/old.jpg"], "an orphan exactly as old as the grace period is deleted");
        result.OrphanObjectKeys.ShouldBe(["media/boundary.jpg", "media/fresh.jpg", "media/old.jpg"]);
        store.ObjectKeys.ShouldBe(["media/fresh.jpg"]);
    }

    [Fact]
    public async Task Sweep_never_deletes_a_referenced_object()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/kept.jpg", [1], "image/jpeg");
        store.SetLastModified("media/kept.jpg", Now.AddDays(-30));
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await sweeper.Sweep("media/", ["media/kept.jpg"], deleteOrphans: true, TimeSpan.Zero, ct);

        // Assert
        result.DeletedOrphanObjectKeys.ShouldBeEmpty();
        store.ObjectKeys.ShouldBe(["media/kept.jpg"]);
    }

    [Fact]
    public async Task Sweep_records_a_failed_deletion_and_continues_with_the_other_orphans()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/a.jpg", [1], "image/jpeg");
        store.Seed("media/b.jpg", [1], "image/jpeg");
        store.FailNext(ObjectStoreOperation.Delete, new IOException("private storage detail"), "media/a.jpg");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await sweeper.Sweep("media/", [], deleteOrphans: true, TimeSpan.Zero, ct);

        // Assert
        result.DeletedOrphanObjectKeys.ShouldBe(["media/b.jpg"]);
        var failure = result.DeleteFailures.ShouldHaveSingleItem();
        failure.ObjectKey.ShouldBe("media/a.jpg");
        failure.FailureType.ShouldBe(nameof(IOException), "the failure carries its type but never its message");
    }

    [Fact]
    public async Task Sweep_lets_a_failure_outside_the_store_error_family_propagate()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/a.jpg", [1], "image/jpeg");
        store.FailNext(ObjectStoreOperation.Delete, new FormatException("unexpected"));
        var ct = TestContext.Current.CancellationToken;
        Func<Task> sweep = async () => await sweeper.Sweep("media/", [], deleteOrphans: true, TimeSpan.Zero, ct);

        // Act, Assert
        await sweep.ShouldThrow<FormatException>();
    }

    [Fact]
    public async Task Sweep_rejects_a_negative_grace_period()
    {
        // Arrange
        var (_, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        var ct = TestContext.Current.CancellationToken;
        Func<Task> sweep = async () => await sweeper.Sweep("media/", [], deleteOrphans: true, TimeSpan.FromSeconds(-1), ct);

        // Act
        var exception = await sweep.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("orphanGracePeriod");
    }

    [Fact]
    public async Task Sweep_scopes_the_inventory_to_the_prefix()
    {
        // Arrange
        var (store, sweeper) = ObjectOrphanSweeperTestFactory.Create();
        store.Seed("media/a.jpg", [1], "image/jpeg");
        store.Seed("documents/a.pdf", [1], "application/pdf");
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await sweeper.Sweep("media/", [], deleteOrphans: true, TimeSpan.Zero, ct);

        // Assert
        result.DeletedOrphanObjectKeys.ShouldBe(["media/a.jpg"]);
        store.ObjectKeys.ShouldBe(["documents/a.pdf"]);
    }

    [Fact]
    public void The_constructor_rejects_missing_dependencies()
    {
        // Arrange
        Func<object> withoutStore = () => new ObjectOrphanSweeper(null!, TimeProvider.System);
        Func<object> withoutClock = () => new ObjectOrphanSweeper(new InMemoryObjectStore(), null!);

        // Act
        var storeException = withoutStore.ShouldThrow<ArgumentNullException>();
        var clockException = withoutClock.ShouldThrow<ArgumentNullException>();

        // Assert
        storeException.ParamName.ShouldBe("objectStore");
        clockException.ParamName.ShouldBe("timeProvider");
    }
}
