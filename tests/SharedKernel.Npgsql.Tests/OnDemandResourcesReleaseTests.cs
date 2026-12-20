using System.Collections.Concurrent;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests OnDemandResources.Release, which disposes one started key so that its next demand starts it again.</summary>
public sealed class OnDemandResourcesReleaseTests
{
    [Fact]
    public async Task A_released_key_is_disposed_and_starts_again_on_the_next_demand()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var started = new ConcurrentQueue<AsyncDisposableMarker>();
        await using var resources = new OnDemandResources<AsyncDisposableMarker>((_, _) =>
        {
            var marker = new AsyncDisposableMarker();
            started.Enqueue(marker);
            return Task.FromResult(marker);
        });
        var first = await resources.Get("stack", ct);

        // Act
        await resources.Release("stack");
        var second = await resources.Get("stack", ct);

        // Assert
        first.DisposeCount.ShouldBe(1, "release must dispose the started value once");
        second.ShouldNotBeSameAs(first, "the next demand must start the key again");
        second.DisposeCount.ShouldBe(0);
        started.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Releasing_one_key_leaves_the_other_keys_running()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var resources = new OnDemandResources<AsyncDisposableMarker>((_, _) => Task.FromResult(new AsyncDisposableMarker()));
        var released = await resources.Get("isolated", ct);
        var shared = await resources.Get("shared", ct);

        // Act
        await resources.Release("isolated");
        var sharedAgain = await resources.Get("shared", ct);

        // Assert
        released.DisposeCount.ShouldBe(1);
        shared.DisposeCount.ShouldBe(0, "a release must not touch another key");
        sharedAgain.ShouldBeSameAs(shared, "the other key keeps its started value");
    }

    [Fact]
    public async Task Releasing_a_key_that_never_started_starts_nothing()
    {
        // Arrange
        var starts = 0;
        await using var resources = new OnDemandResources<string>((key, token) =>
        {
            _ = Interlocked.Increment(ref starts);
            return Task.FromResult(key);
        });

        // Act
        await resources.Release("never");

        // Assert
        starts.ShouldBe(0, "release must never start a value");
    }

    [Fact]
    public async Task A_failed_disposal_is_reported_and_the_key_starts_again_on_the_next_demand()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var failure = new InvalidOperationException("stopping the stack failed");
        var attempt = 0;
        await using var resources = new OnDemandResources<AsyncDisposableMarker>((_, _) =>
            Task.FromResult(Interlocked.Increment(ref attempt) == 1 ? new AsyncDisposableMarker(failure) : new AsyncDisposableMarker()));
        var first = await resources.Get("stack", ct);
        Func<Task> release = async () => await resources.Release("stack");

        // Act
        var reported = await release.ShouldThrow<InvalidOperationException>();
        var second = await resources.Get("stack", ct);

        // Assert
        reported.ShouldBeSameAs(failure, "the disposal failure must surface from release, not be swallowed");
        first.DisposeCount.ShouldBe(1);
        second.ShouldNotBeSameAs(first, "a failed release must not keep the key from starting again");
    }

    [Fact]
    public async Task A_demand_that_waits_for_a_start_that_release_cancels_receives_the_next_start()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var pending = new ControlledStart<string>();
        var starts = 0;
        await using var resources = new OnDemandResources<string>(async (_, token) =>
            Interlocked.Increment(ref starts) == 1 ? await pending.Start(token) : "restarted");
        var demand = resources.Get("stack", ct);

        // Act
        var release = resources.Release("stack").AsTask();
        await pending.TokenCancelled;
        pending.Abandon();
        await release;
        var value = await demand.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // Assert
        value.ShouldBe("restarted", "a demand that overlaps a release must not see the cancellation release requested");
        starts.ShouldBe(2);
    }

    [Fact]
    public async Task A_start_that_faults_during_release_reports_its_own_disposed_exception()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var start = new ControlledStart<string>();
        var failure = new ObjectDisposedException("start dependency");
        await using var resources = new OnDemandResources<string>(async (_, token) => await start.Start(token));
        var pending = resources.Get("stack", ct);
        var release = resources.Release("stack").AsTask();
        await start.TokenCancelled;

        // Act
        start.Fail(failure);
        Func<Task> demand = async () => await pending;
        Func<Task> stop = async () => await release;
        var demandFailure = await demand.ShouldThrow<ObjectDisposedException>();
        var releaseFailure = await stop.ShouldThrow<ObjectDisposedException>();

        // Assert
        demandFailure.ShouldBeSameAs(failure);
        releaseFailure.ShouldBeSameAs(failure);
        start.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task A_demand_during_a_release_starts_the_key_again_only_after_the_previous_value_is_disposed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var starts = 0;
        await using var resources = new OnDemandResources<IAsyncDisposable>((_, _) => Task.FromResult(Interlocked.Increment(ref starts) == 1
            ? new BlockedDisposal(new InvalidOperationException("slow stop failed"))
            : (IAsyncDisposable)new AsyncDisposableMarker()));
        var blocked = (BlockedDisposal)await resources.Get("stack", ct);
        var release = resources.Release("stack").AsTask();
        await blocked.Entered;
        Func<Task> stopped = async () => await release;

        // Act
        var demand = resources.Get("stack", ct);
        var startsBeforeTheStopFinished = Volatile.Read(ref starts);
        blocked.Finish();
        _ = await stopped.ShouldThrow<InvalidOperationException>();
        var restarted = await demand.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // Assert
        startsBeforeTheStopFinished.ShouldBe(1, "a key holds at most one live value: its next start waits for the release");
        restarted.ShouldBeOfType<AsyncDisposableMarker>();
        starts.ShouldBe(2);
    }

    [Fact]
    public async Task Demands_racing_a_release_always_get_a_value_and_every_started_value_is_disposed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var started = new ConcurrentBag<AsyncDisposableMarker>();
        var refused = 0;

        // Act
        for (var attempt = 0; attempt < 1000; attempt++)
        {
            var resources = new OnDemandResources<AsyncDisposableMarker>((_, _) =>
            {
                var marker = new AsyncDisposableMarker();
                started.Add(marker);
                return Task.FromResult(marker);
            });
            _ = await resources.Get("racing", ct);
            using var gate = new Barrier(2);
            var demand = Task.Run(
                async () =>
                {
                    gate.SignalAndWait(ct);
                    return await resources.Get("racing", ct);
                },
                ct);
            var release = Task.Run(
                async () =>
                {
                    gate.SignalAndWait(ct);
                    await resources.Release("racing");
                },
                ct);
            await release;
            await Task.WhenAny(demand);
            refused += demand.IsCompletedSuccessfully ? 0 : 1;
            await resources.DisposeAsync();
        }

        // Assert
        refused.ShouldBe(0, "a demand that overlaps a release gets the released value or a new one, never a failure");
        started.Where(marker => marker.DisposeCount != 1).ShouldBeEmpty("every started value must be disposed exactly once");
    }

    [Fact]
    public async Task Disposal_waits_for_a_release_in_flight()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var failure = new InvalidOperationException("slow stop failed");
        var resources = new OnDemandResources<BlockedDisposal>((_, _) => Task.FromResult(new BlockedDisposal(failure)));
        var blocked = await resources.Get("stack", ct);
        var release = resources.Release("stack").AsTask();
        await blocked.Entered;
        Func<Task> stopped = async () => await release;

        // Act
        var disposal = resources.DisposeAsync().AsTask();
        var disposedBeforeTheStopFinished = disposal.IsCompleted;
        blocked.Finish();
        var reported = await stopped.ShouldThrow<InvalidOperationException>();
        await disposal.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // Assert
        disposedBeforeTheStopFinished.ShouldBeFalse("disposal must not finish while a released value is still being disposed");
        reported.ShouldBeSameAs(failure, "the release reports its failure; disposal does not repeat it");
    }

    [Fact]
    public async Task A_blank_key_is_refused_by_release()
    {
        // Arrange
        await using var resources = new OnDemandResources<string>((key, _) => Task.FromResult(key));
        Func<Task> blank = async () => await resources.Release(" ");

        // Act
        var refused = await blank.ShouldThrow<ArgumentException>();

        // Assert
        refused.ParamName.ShouldBe("key");
    }
}
