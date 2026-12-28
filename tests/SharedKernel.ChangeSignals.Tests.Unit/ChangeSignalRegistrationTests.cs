using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>Tests the registration of the hub in a service collection.</summary>
public sealed class ChangeSignalRegistrationTests
{
    [Fact]
    public async Task The_in_memory_registration_serves_the_contract_and_the_publisher_from_one_hub()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var services = new ServiceCollection();
        _ = services.AddInMemoryChangeSignals(["runs"]);
        await using var provider = services.BuildServiceProvider();
        var subscriber = new SignalRecorder();

        // Act
        var signals = provider.GetRequiredService<IChangeSignals>();
        var hub = provider.GetRequiredService<ChangeSignalHub>();
        using var subscription = signals.Subscribe([new ChangeTopic("runs", "1")], subscriber.Handle);
        hub.Publish(new ChangeTopic("runs", "1"));
        var received = await subscriber.Received(1, ct);

        // Assert
        signals.ShouldBeSameAs(hub);
        received.ShouldBe([ChangeSignal.Changed(new ChangeTopic("runs", "1"))]);
        signals.Position.ShouldBe(1);
    }

    [Fact]
    public async Task The_registered_hub_logs_to_the_logger_of_the_host_and_uses_the_given_queue_capacity()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var logs = new RecordingLoggerProvider();
        var services = new ServiceCollection();
        _ = services.AddSingleton<ILoggerFactory>(new SingleProviderLoggerFactory(logs));
        _ = services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        _ = services.AddChangeSignalHub(["runs"], subscriberQueueCapacity: 1);
        await using var provider = services.BuildServiceProvider();
        var hub = provider.GetRequiredService<ChangeSignalHub>();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var subscriber = new SignalRecorder
        {
            Then = async (signal, _) =>
            {
                if (signal == ChangeSignal.Changed(new ChangeTopic("runs", "1")))
                {
                    await release.Task;
                    throw new InvalidOperationException("handler-failure");
                }
            },
        };
        using var subscription = hub.Subscribe([new ChangeTopic("runs")], subscriber.Handle);

        // Act
        hub.Publish(new ChangeTopic("runs", "1"));
        _ = await subscriber.Received(1, ct);
        hub.Publish(new ChangeTopic("runs", "2"));
        hub.Publish(new ChangeTopic("runs", "3"));
        release.SetResult();
        var received = await subscriber.Received(2, ct);

        // Assert
        received[1].ShouldBe(ChangeSignal.CatchUp, "a capacity of one queued the second signal and overflowed on the third");
        logs.CategoryNames.ShouldBe(["SharedKernel.ChangeSignals.ChangeSignalHub"]);
        logs.Records.ShouldHaveSingleItem().EventId.Id.ShouldBe(3101);
    }

    [Fact]
    public void Disposing_the_service_provider_synchronously_while_a_handler_runs_does_not_throw()
    {
        // Arrange
        var services = new ServiceCollection();
        _ = services.AddInMemoryChangeSignals(["runs"]);
        var provider = services.BuildServiceProvider();
        var hub = provider.GetRequiredService<ChangeSignalHub>();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _ = hub.Subscribe([new ChangeTopic("runs")], (_, _) =>
        {
            entered.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            return ValueTask.CompletedTask;
        });
        hub.Publish(new ChangeTopic("runs"));
        var started = entered.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Func<object?> subscribeAgain = () => hub.Subscribe([new ChangeTopic("runs")], static (_, _) => ValueTask.CompletedTask);

        // Act
        provider.Dispose();
        release.Set();

        // Assert
        started.ShouldBeTrue("the handler was running when the provider was disposed");
        _ = subscribeAgain.ShouldThrow<ObjectDisposedException>();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_second_registration_is_refused(bool firstInMemory, bool secondInMemory)
    {
        // Arrange
        var services = new ServiceCollection();
        _ = firstInMemory ? services.AddInMemoryChangeSignals(["runs"]) : services.AddChangeSignalHub(["runs"]);
        Func<object?> registerAgain = () => secondInMemory ? services.AddInMemoryChangeSignals(["jobs"]) : services.AddChangeSignalHub(["jobs"]);

        // Act
        var exception = registerAgain.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Change signals are already registered.");
    }

    [Fact]
    public void A_registration_checks_its_channels_and_capacity_at_once()
    {
        // Arrange
        var services = new ServiceCollection();
        Func<object?> withoutChannels = () => services.AddInMemoryChangeSignals([]);
        Func<object?> withoutCapacity = () => services.AddInMemoryChangeSignals(["runs"], 0);

        // Act
        var noChannels = withoutChannels.ShouldThrow<ArgumentException>();
        var noCapacity = withoutCapacity.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        noChannels.ParamName.ShouldBe("channels");
        noCapacity.ParamName.ShouldBe("subscriberQueueCapacity");
        services.ShouldBeEmpty("a refused registration adds nothing");
    }
}
