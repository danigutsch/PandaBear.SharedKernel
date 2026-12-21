using Microsoft.Extensions.Time.Testing;
using SharedKernel.Testing;

namespace SharedKernel.Caching.Tests.Unit;

/// <summary>
/// Tests the revision-keyed read cache: values are reused while the shared revision is unchanged, the revision is read at most once per
/// interval, and a newer revision replaces every cached value.
/// </summary>
[TestScope(TestScope.Unit)]
public sealed class RevisionCacheTests
{
    [Fact]
    public async Task The_first_read_loads_the_value_at_the_current_revision()
    {
        // Arrange
        var scenario = RevisionCacheScenario.Empty(7);

        // Act
        var value = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("pt@7");
        scenario.Source.Loads.ShouldBe([("pt", 7L)]);
    }

    [Fact]
    public async Task Within_the_interval_the_cached_value_is_returned_without_reading_the_revision_again()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(1, TestContext.Current.CancellationToken);
        scenario.Source.Revision = 2;
        scenario.JustBeforeTheIntervalEnds();

        // Act
        var value = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("pt@1");
        scenario.Source.RevisionReads.ShouldBe(1);
        scenario.Source.Loads.Count.ShouldBe(1);
    }

    [Fact]
    public async Task After_the_interval_an_unchanged_revision_keeps_the_cached_value()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(3, TestContext.Current.CancellationToken);
        scenario.TheIntervalEnds();

        // Act
        var value = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("pt@3");
        scenario.Source.RevisionReads.ShouldBe(2);
        scenario.Source.Loads.Count.ShouldBe(1);
    }

    [Fact]
    public async Task After_the_interval_a_newer_revision_reloads_every_key()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(3, TestContext.Current.CancellationToken);
        await scenario.Cache.Get("en", TestContext.Current.CancellationToken);
        scenario.Source.Revision = 4;
        scenario.TheIntervalEnds();

        // Act
        var portuguese = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);
        var english = await scenario.Cache.Get("en", TestContext.Current.CancellationToken);

        // Assert
        (portuguese, english).ShouldBe(("pt@4", "en@4"));
        scenario.Source.Loads.ShouldBe([("pt", 3L), ("en", 3L), ("pt", 4L), ("en", 4L)]);
    }

    [Fact]
    public async Task A_revision_that_goes_back_is_ignored()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(9, TestContext.Current.CancellationToken);
        scenario.Source.Revision = 8;
        scenario.TheIntervalEnds();

        // Act
        var value = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("pt@9");
        scenario.Source.Loads.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_load_is_not_cached()
    {
        // Arrange
        var scenario = RevisionCacheScenario.Empty(1);
        scenario.Source.LoadFailure = new InvalidOperationException("database down");
        Func<Task> failing = async () => await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);
        await failing.ShouldThrow<InvalidOperationException>();

        // Act
        var value = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("pt@1");
        scenario.Source.Loads.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_slow_load_of_an_older_revision_does_not_replace_the_newer_value()
    {
        // Arrange
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = RevisionCacheScenario.Empty(1);
        scenario.Source.PendingLoad = pending;
        var slow = scenario.Cache.Get("pt", TestContext.Current.CancellationToken).AsTask();
        scenario.Source.Revision = 2;
        scenario.TheIntervalEnds();
        var fresh = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Act
        pending.SetResult("pt@1");
        var slowValue = await slow;
        var after = await scenario.Cache.Get("pt", TestContext.Current.CancellationToken);

        // Assert
        slowValue.ShouldBe("pt@1");
        fresh.ShouldBe("pt@2");
        after.ShouldBe("pt@2");
        scenario.Source.Loads.ShouldBe([("pt", 1L), ("pt", 2L)]);
    }

    [Fact]
    public async Task Callers_that_arrive_while_the_revision_is_read_share_that_read()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(1, TestContext.Current.CancellationToken);
        var pending = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Source.PendingRevision = pending;
        scenario.TheIntervalEnds();
        var first = scenario.Cache.Get("pt", TestContext.Current.CancellationToken).AsTask();
        var second = scenario.Cache.Get("en", TestContext.Current.CancellationToken).AsTask();

        // Act
        pending.SetResult(2);
        var values = await Task.WhenAll(first, second);

        // Assert
        values.ShouldBe(["pt@2", "en@2"]);
        scenario.Source.RevisionReads.ShouldBe(2);
    }

    [Fact]
    public async Task A_caller_whose_shared_read_was_cancelled_by_another_caller_reads_again()
    {
        // Arrange
        var scenario = await RevisionCacheScenario.WithPortugueseCached(1, TestContext.Current.CancellationToken);
        scenario.Source.PendingRevision = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        scenario.Source.Revision = 2;
        scenario.TheIntervalEnds();
        using var cancellation = new CancellationTokenSource();
        var cancelled = scenario.Cache.Get("pt", cancellation.Token).AsTask();
        var waiting = scenario.Cache.Get("pt", TestContext.Current.CancellationToken).AsTask();

        // Act
        await cancellation.CancelAsync();
        var value = await waiting;
        await Task.WhenAny(cancelled);

        // Assert
        cancelled.IsCanceled.ShouldBeTrue();
        value.ShouldBe("pt@2");
        scenario.Source.RevisionReads.ShouldBe(3);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_revision_read()
    {
        // Arrange
        var scenario = RevisionCacheScenario.Empty(1);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        Func<Task> act = async () => await scenario.Cache.Get("pt", cancellation.Token);

        // Assert
        await act.ShouldThrow<OperationCanceledException>();
        scenario.Source.Loads.ShouldBeEmpty();
    }

    [Fact]
    public void Invalid_arguments_are_rejected()
    {
        // Arrange
        var source = new RevisionSource();
        var time = new FakeTimeProvider();
        var interval = RevisionCacheScenario.Interval;

        // Act
        Action noRevision = () => _ = new RevisionCache<string, string>(null!, source.Load, interval, time);
        Action noLoad = () => _ = new RevisionCache<string, string>(source.ReadRevision, null!, interval, time);
        Action negative = () => _ = new RevisionCache<string, string>(source.ReadRevision, source.Load, TimeSpan.FromTicks(-1), time);
        Action noTime = () => _ = new RevisionCache<string, string>(source.ReadRevision, source.Load, interval, null!);

        // Assert
        noRevision.ShouldThrow<ArgumentNullException>();
        noLoad.ShouldThrow<ArgumentNullException>();
        negative.ShouldThrow<ArgumentOutOfRangeException>();
        noTime.ShouldThrow<ArgumentNullException>();
    }
}
