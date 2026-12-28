namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>Tests which subscribers a published signal reaches.</summary>
public sealed class ChangeSignalMatchingTests
{
    [Theory]
    [InlineData("1", "1", true)]
    [InlineData("1", "2", false)]
    [InlineData(null, "1", true)]
    [InlineData("1", null, true)]
    [InlineData(null, null, true)]
    public async Task A_change_reaches_a_subscriber_when_either_side_has_no_key_or_the_keys_are_equal(string? subscribedKey, string? changedKey, bool reaches)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(new ChangeTopic(HubScenario.Runs, subscribedKey));
        var changed = new ChangeTopic(HubScenario.Runs, changedKey);
        IReadOnlyList<ChangeSignal> expected = reaches ? [ChangeSignal.Changed(changed), ChangeSignal.CatchUp] : [ChangeSignal.CatchUp];

        // Act
        scenario.Hub.Publish(changed);
        scenario.Hub.PublishCatchUp();
        var received = await subscriber.Received(expected.Count, ct);

        // Assert
        received.ShouldBe(expected, "signals arrive in order, so the catch-up closes the list of what was delivered before it");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    public async Task A_change_on_another_channel_does_not_reach_a_subscriber(string? subscribedKey)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(new ChangeTopic(HubScenario.Runs, subscribedKey));

        // Act
        scenario.Hub.Publish(HubScenario.AllJobs);
        scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, "1"));
        scenario.Hub.PublishCatchUp();
        var received = await subscriber.Received(1, ct);

        // Assert
        received.ShouldBe([ChangeSignal.CatchUp]);
    }

    [Fact]
    public async Task A_catch_up_reaches_every_subscriber()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var keyed = scenario.Subscribe(HubScenario.Run("1"));
        var unkeyed = scenario.Subscribe(HubScenario.AllJobs);

        // Act
        scenario.Hub.PublishCatchUp();
        var keyedReceived = await keyed.Received(1, ct);
        var unkeyedReceived = await unkeyed.Received(1, ct);

        // Assert
        keyedReceived.ShouldBe([ChangeSignal.CatchUp]);
        unkeyedReceived.ShouldBe([ChangeSignal.CatchUp]);
    }

    [Fact]
    public async Task A_subscription_with_several_topics_receives_the_changes_of_each()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.Run("1"), HubScenario.AllJobs);

        // Act
        scenario.Hub.Publish(HubScenario.Run("1"));
        scenario.Hub.Publish(HubScenario.Run("2"));
        scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, "9"));
        var received = await subscriber.Received(2, ct);

        // Assert
        received.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1")), ChangeSignal.Changed(new ChangeTopic(HubScenario.Jobs, "9"))]);
    }

    [Fact]
    public async Task A_change_that_matches_two_topics_of_one_subscription_arrives_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.Started();
        var subscriber = scenario.Subscribe(HubScenario.AllRuns, HubScenario.Run("1"));

        // Act
        scenario.Hub.Publish(HubScenario.Run("1"));
        scenario.Hub.PublishCatchUp();
        var received = await subscriber.Received(2, ct);

        // Assert
        received.ShouldBe([ChangeSignal.Changed(HubScenario.Run("1")), ChangeSignal.CatchUp]);
    }

    [Fact]
    public async Task Subscribing_to_a_channel_the_host_did_not_configure_is_refused()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        ChangeTopic[] topics = [HubScenario.AllRuns, new ChangeTopic("orders")];
        Func<object?> act = () => scenario.Hub.Subscribe(topics, static (_, _) => ValueTask.CompletedTask);

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("topics");
        exception.Message.ShouldContain("orders", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Subscribing_to_no_topic_is_refused()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        Func<object?> act = () => scenario.Hub.Subscribe([], static (_, _) => ValueTask.CompletedTask);

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("topics");
    }

    [Fact]
    public async Task Publishing_on_a_channel_the_host_did_not_configure_is_refused()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        Action act = () => scenario.Hub.Publish(new ChangeTopic("orders"));

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("topic");
        scenario.Hub.Position.ShouldBe(0, "a refused signal was not received");
    }

    [Fact]
    public async Task The_position_grows_with_every_signal_even_without_subscribers()
    {
        // Arrange
        await using var scenario = HubScenario.Started();

        // Act
        var initial = scenario.Hub.Position;
        scenario.Hub.Publish(HubScenario.AllRuns);
        var afterChange = scenario.Hub.Position;
        scenario.Hub.PublishCatchUp();
        var afterCatchUp = scenario.Hub.Position;

        // Assert
        initial.ShouldBe(0);
        afterChange.ShouldBe(1);
        afterCatchUp.ShouldBe(2);
    }

    [Fact]
    public async Task The_hub_lists_its_configured_channels()
    {
        // Arrange
        await using var scenario = HubScenario.Started();

        // Act
        string[] channels = [.. scenario.Hub.Channels.Order(StringComparer.Ordinal)];

        // Assert
        channels.ShouldBe([HubScenario.Jobs, HubScenario.Runs]);
    }

    [Fact]
    public void A_hub_without_channels_is_refused()
    {
        // Arrange
        Func<object?> act = static () => new ChangeSignalHub([], new RecordingLogger<ChangeSignalHub>());

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("channels");
    }

    [Fact]
    public void A_hub_with_a_blank_channel_is_refused()
    {
        // Arrange
        Func<object?> act = static () => new ChangeSignalHub(["runs", " "], new RecordingLogger<ChangeSignalHub>());

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("channels");
    }

    [Fact]
    public void A_hub_whose_subscribers_could_queue_nothing_is_refused()
    {
        // Arrange
        Func<object?> act = static () => new ChangeSignalHub(["runs"], new RecordingLogger<ChangeSignalHub>(), 0);

        // Act
        var exception = act.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("subscriberQueueCapacity");
    }
}
