using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>Tests how signals travel from the publisher to a handler: order, overflow, failures, unsubscribing and disposal.</summary>
public sealed class ChangeSignalDeliveryTests
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BlockedProbe = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task A_subscriber_receives_its_signals_one_at_a_time_in_the_order_they_were_published()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        var running = 0;
        var overlapped = false;
        subscriber.Then = async (_, _) =>
        {
            overlapped |= Interlocked.Increment(ref running) > 1;
            await Task.Yield();
            _ = Interlocked.Decrement(ref running);
        };
        var keys = Enumerable.Range(0, 40).Select(static index => index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();

        // Act
        foreach (var key in keys)
        {
            scenario.Hub.Publish(HubScenario.Run(key));
        }

        var received = await subscriber.Received(keys.Length, ct);

        // Assert
        received.Select(static signal => signal.Topic?.Key).ShouldBe(keys);
        overlapped.ShouldBeFalse("a subscriber's handler never runs twice at once");
    }

    [Fact]
    public async Task The_publisher_does_not_wait_for_a_handler()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = scenario.Subscribe(HubScenario.AllRuns);
        blocked.Then = async (_, handlerToken) => await release.Task.WaitAsync(handlerToken);
        var other = scenario.Subscribe(HubScenario.AllRuns);

        // Act
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await blocked.Received(1, ct);
        scenario.Hub.Publish(HubScenario.Run("2"));
        var received = await other.Received(2, ct);
        release.SetResult();

        // Assert
        received.ShouldHaveCount(2, "a blocked subscriber holds back neither the publisher nor another subscriber");
    }

    [Fact]
    public async Task An_overflowing_queue_becomes_exactly_one_catch_up_and_delivery_goes_on()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.WithQueueCapacity(2);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        subscriber.Then = async (signal, handlerToken) =>
        {
            if (signal == ChangeSignal.Changed(HubScenario.Run("first")))
            {
                await release.Task.WaitAsync(handlerToken);
            }
        };
        scenario.Hub.Publish(HubScenario.Run("first"));
        _ = await subscriber.Received(1, ct);

        // Act
        foreach (var key in (string[])["queued-1", "queued-2", "overflow-1", "overflow-2", "overflow-3"])
        {
            scenario.Hub.Publish(HubScenario.Run(key));
        }

        release.SetResult();
        var afterOverflow = await subscriber.Received(2, ct);
        scenario.Hub.Publish(HubScenario.Run("later"));
        var received = await subscriber.Received(3, ct);

        // Assert
        afterOverflow.ShouldBe([ChangeSignal.Changed(HubScenario.Run("first")), ChangeSignal.CatchUp], "the catch-up stands for the queued and the overflowing signals alike");
        received.ShouldBe([ChangeSignal.Changed(HubScenario.Run("first")), ChangeSignal.CatchUp, ChangeSignal.Changed(HubScenario.Run("later"))]);
        scenario.Hub.Position.ShouldBe(7, "the position counts every received signal, also the ones a subscriber collapsed");
    }

    [Fact]
    public async Task An_overflow_of_one_subscriber_does_not_touch_another()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.WithQueueCapacity(1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = scenario.Subscribe(HubScenario.AllRuns);
        slow.Then = async (_, handlerToken) => await release.Task.WaitAsync(handlerToken);
        var fast = scenario.Subscribe(HubScenario.AllRuns);
        string[] keys = ["1", "2", "3", "4"];

        // Act
        foreach (var (index, key) in keys.Index())
        {
            scenario.Hub.Publish(HubScenario.Run(key));
            _ = await fast.Received(index + 1, ct);
        }

        var received = fast.Signals;
        release.SetResult();

        // Assert
        received.ShouldBe(keys.Select(static key => ChangeSignal.Changed(HubScenario.Run(key))).ToArray());
    }

    [Fact]
    public async Task A_failing_handler_is_logged_and_later_signals_still_reach_it_and_the_others()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var failure = new InvalidOperationException("handler-failure");
        var failing = scenario.Subscribe(HubScenario.AllRuns);
        failing.Then = (signal, _) => signal == ChangeSignal.Changed(HubScenario.Run("1")) ? throw failure : ValueTask.CompletedTask;
        var healthy = scenario.Subscribe(HubScenario.AllRuns);

        // Act
        scenario.Hub.Publish(HubScenario.Run("1"));
        scenario.Hub.Publish(HubScenario.Run("2"));
        var failingReceived = await failing.Received(2, ct);
        var healthyReceived = await healthy.Received(2, ct);

        // Assert
        failingReceived.ShouldHaveCount(2, "the failure of one delivery does not end the subscription");
        healthyReceived.ShouldHaveCount(2);
        var record = scenario.Logger.Records.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.EventId.ShouldBe(new EventId(3101, "ChangeSignalHandlerFailed"));
        record.Message.ShouldBe("A change signal handler failed. Error type: System.InvalidOperationException.");
        record.Exception.ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task A_handler_that_fails_after_its_first_await_is_logged_too()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        subscriber.Then = async (signal, _) =>
        {
            await Task.Yield();
            if (signal == ChangeSignal.Changed(HubScenario.Run("1")))
            {
                throw new TimeoutException("handler-failure");
            }
        };

        // Act
        scenario.Hub.Publish(HubScenario.Run("1"));
        scenario.Hub.Publish(HubScenario.Run("2"));
        _ = await subscriber.Received(2, ct);

        // Assert
        var record = scenario.Logger.Records.ShouldHaveSingleItem();
        record.Exception.ShouldBeOfType<TimeoutException>();
    }

    [Fact]
    public async Task Unsubscribing_stops_delivery_to_that_subscriber_only()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var leaving = new SignalRecorder();
        var subscription = scenario.Hub.Subscribe([HubScenario.AllRuns], leaving.Handle);
        var staying = scenario.Subscribe(HubScenario.AllRuns);
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await leaving.Received(1, ct);

        // Act
        subscription.Dispose();
        subscription.Dispose();
        scenario.Hub.Publish(HubScenario.Run("2"));
        scenario.Hub.PublishCatchUp();
        var stayingReceived = await staying.Received(3, ct);

        // Assert
        stayingReceived.ShouldHaveCount(3);
        leaving.Signals.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1"))]);
    }

    [Fact]
    public async Task Unsubscribing_inside_the_handler_is_safe_and_drops_what_is_still_queued()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscriber = new SignalRecorder();
        IDisposable? subscription = null;
        subscriber.Then = async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            subscription?.Dispose();
        };
        subscription = scenario.Hub.Subscribe([HubScenario.AllRuns], subscriber.Handle);
        var witness = scenario.Subscribe(HubScenario.AllRuns);
        scenario.Hub.Publish(HubScenario.Run("1"));
        await entered.Task.WaitAsync(WaitBound, ct);
        scenario.Hub.Publish(HubScenario.Run("2"));
        var witnessed = await witness.Received(2, ct);

        // Act
        release.SetResult();
        await scenario.Hub.DisposeAsync();

        // Assert
        subscriber.Signals.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1"))], "disposal waited for the delivery of the unsubscribed handler, which skipped the queued signal");
        witnessed.ShouldHaveCount(2);
        scenario.Logger.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task Disposing_the_hub_cancels_a_running_handler_and_drops_pending_signals_without_logging_a_failure()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        subscriber.Then = static async (_, handlerToken) => await Task.Delay(Timeout.InfiniteTimeSpan, handlerToken);
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await subscriber.Received(1, ct);
        scenario.Hub.Publish(HubScenario.Run("2"));
        scenario.Hub.Publish(HubScenario.Run("3"));

        // Act
        await scenario.Hub.DisposeAsync();
        await scenario.Hub.DisposeAsync();

        // Assert
        subscriber.Cancellations.ShouldBe(1, "disposal waits for the handler it cancelled");
        subscriber.Signals.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1"))]);
        scenario.Logger.Records.ShouldBeEmpty("a handler that stops because its subscription ended did not fail");
    }

    [Fact]
    public async Task Disposing_the_hub_synchronously_stops_delivery_without_waiting_for_a_handler()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        subscriber.Then = async (_, _) => await release.Task;
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await subscriber.Received(1, ct);
        scenario.Hub.Publish(HubScenario.Run("2"));

        // Act
        scenario.DisposeWithoutWaiting();
        scenario.DisposeWithoutWaiting();
        release.SetResult();
        await scenario.Hub.DisposeAsync();

        // Assert
        subscriber.Signals.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1"))]);
        scenario.Logger.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_disposed_hub_ignores_signals_and_refuses_subscribers()
    {
        // Arrange
        var scenario = HubScenario.Started();
        scenario.Hub.Publish(HubScenario.AllRuns);
        await scenario.Hub.DisposeAsync();
        Func<object?> act = () => scenario.Hub.Subscribe([HubScenario.AllRuns], static (_, _) => ValueTask.CompletedTask);

        // Act
        scenario.Hub.Publish(HubScenario.AllRuns);
        scenario.Hub.PublishCatchUp();
        var exception = act.ShouldThrow<ObjectDisposedException>();

        // Assert
        exception.ObjectName.ShouldBe(typeof(ChangeSignalHub).FullName);
        scenario.Hub.Position.ShouldBe(1, "a listener that is still stopping may publish into a disposed hub, which neither throws nor counts");
    }

    [Fact]
    public async Task Unsubscribing_after_the_hub_was_disposed_is_safe()
    {
        // Arrange
        var scenario = HubScenario.Started();
        var subscription = scenario.Hub.Subscribe([HubScenario.AllRuns], static (_, _) => ValueTask.CompletedTask);
        await scenario.Hub.DisposeAsync();

        // Act
        subscription.Dispose();

        // Assert
        scenario.Logger.Records.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(StackOverflowException))]
    public async Task A_handler_failure_that_a_process_does_not_survive_is_not_logged_as_a_handler_failure(Type failure)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns);
        subscriber.Then = (_, _) => throw (Exception)Activator.CreateInstance(failure)!;
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await subscriber.Received(1, ct);

        // Act
        await scenario.Hub.DisposeAsync();

        // Assert
        scenario.Logger.Records.ShouldBeEmpty("the hub reports only the failures that a handler can recover from");
    }

    [Fact]
    public async Task Disposing_the_hub_waits_for_a_running_handler_that_unsubscribed_before_another_subscriber_did()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var scenario = HubScenario.Started();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = new SignalRecorder { Then = async (_, _) => await release.Task };
        var runningSubscription = scenario.Hub.Subscribe([HubScenario.AllRuns], running.Handle);
        var idleSubscription = scenario.Hub.Subscribe([HubScenario.AllJobs], static (_, _) => ValueTask.CompletedTask);
        scenario.Hub.Publish(HubScenario.Run("1"));
        _ = await running.Received(1, ct);
        runningSubscription.Dispose();
        idleSubscription.Dispose();

        // Act
        var disposal = scenario.Hub.DisposeAsync().AsTask();
        var endedWhileHandlerRan = await Task.WhenAny(disposal, Task.Delay(BlockedProbe, ct)) == disposal;
        release.SetResult();
        await disposal.WaitAsync(WaitBound, ct);

        // Assert
        endedWhileHandlerRan.ShouldBeFalse("a later unsubscription does not make the hub forget a handler that still runs");
    }

    [Fact]
    public async Task The_hub_lets_go_of_a_subscriber_that_unsubscribed()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        var subscription = scenario.Hub.Subscribe([HubScenario.AllRuns], static (_, _) => ValueTask.CompletedTask);
        var heldWhileSubscribed = scenario.Hub.SubscriptionCount;

        // Act
        subscription.Dispose();
        var held = scenario.Hub.SubscriptionCount;

        // Assert
        heldWhileSubscribed.ShouldBe(1);
        held.ShouldBe(0, "a hub that lives as long as its host must not keep every subscriber it ever had");
    }
}
