namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>Tests whether a reader of some topics learns that something it would have received was signaled after a position.</summary>
public sealed class ChangeSignalStalenessTests
{
    [Fact]
    public async Task Nothing_changed_when_nothing_was_published()
    {
        // Arrange
        await using var scenario = HubScenario.Started();

        // Act
        var changed = scenario.Hub.ChangedSince(scenario.Hub.Position, [HubScenario.AllRuns]);

        // Assert
        changed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("1", "1", true)]
    [InlineData("1", "2", false)]
    [InlineData(null, "2", true)]
    [InlineData("1", null, true)]
    [InlineData(null, null, true)]
    public async Task A_later_change_counts_when_either_side_has_no_key_or_the_keys_are_equal(string? readKey, string? changedKey, bool expected)
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        var before = scenario.Hub.Position;
        scenario.Hub.Publish(new ChangeTopic(HubScenario.Runs, changedKey));

        // Act
        var changed = scenario.Hub.ChangedSince(before, [new ChangeTopic(HubScenario.Runs, readKey)]);

        // Assert
        changed.ShouldBe(expected, "the check follows the matching rules of delivery");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    public async Task A_later_change_on_another_channel_does_not_count(string? readKey)
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        var before = scenario.Hub.Position;
        scenario.Hub.Publish(HubScenario.AllJobs);
        scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, "1"));

        // Act
        var changed = scenario.Hub.ChangedSince(before, [new ChangeTopic(HubScenario.Runs, readKey)]);

        // Assert
        changed.ShouldBeFalse("a busy channel does not make a reader of another channel stale");
        scenario.Hub.Position.ShouldBe(before + 2, "the position still counts every signal");
    }

    [Fact]
    public async Task A_later_catch_up_counts_for_every_topic()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        var before = scenario.Hub.Position;
        scenario.Hub.PublishCatchUp();

        // Act
        var changed = scenario.Hub.ChangedSince(before, [HubScenario.Run("1")]);

        // Assert
        changed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_change_of_any_of_several_topics_counts()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        var before = scenario.Hub.Position;
        scenario.Hub.Publish(HubScenario.Run("2"));
        scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, "9"));

        // Act
        var changed = scenario.Hub.ChangedSince(before, [HubScenario.Run("1"), HubScenario.AllJobs]);
        var unrelated = scenario.Hub.ChangedSince(before, [HubScenario.Run("1"), new ChangeTopic(HubScenario.Jobs, "8")]);

        // Assert
        changed.ShouldBeTrue();
        unrelated.ShouldBeFalse();
    }

    [Fact]
    public async Task Only_signals_after_the_position_count()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        scenario.Hub.Publish(HubScenario.Run("1"));
        var afterFirst = scenario.Hub.Position;
        scenario.Hub.Publish(HubScenario.Run("2"));

        // Act
        var changed = scenario.Hub.ChangedSince(afterFirst, [HubScenario.Run("1")]);
        var atCurrent = scenario.Hub.ChangedSince(scenario.Hub.Position, [HubScenario.AllRuns]);
        var beyondCurrent = scenario.Hub.ChangedSince(scenario.Hub.Position + 5, [HubScenario.AllRuns]);

        // Assert
        changed.ShouldBeFalse("the matching signal was published before the position");
        atCurrent.ShouldBeFalse();
        beyondCurrent.ShouldBeFalse();
    }

    [Fact]
    public async Task A_position_older_than_the_remembered_signals_counts_as_changed()
    {
        // Arrange
        await using var scenario = HubScenario.WithHistoryCapacity(3);
        var before = scenario.Hub.Position;
        foreach (var key in (string[])["1", "2", "3", "4"])
        {
            scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, key));
        }

        // Act
        var changed = scenario.Hub.ChangedSince(before, [HubScenario.AllRuns]);

        // Assert
        changed.ShouldBeTrue("the first signal is forgotten, so it may have been one of the reader's");
    }

    [Fact]
    public async Task The_hub_remembers_only_the_newest_signals_and_still_answers_exactly_inside_them()
    {
        // Arrange
        await using var scenario = HubScenario.WithHistoryCapacity(3);
        scenario.Hub.Publish(HubScenario.Run("old"));
        var afterOld = scenario.Hub.Position;
        foreach (var key in (string[])["1", "2", "3"])
        {
            scenario.Hub.Publish(new ChangeTopic(HubScenario.Jobs, key));
        }

        var beforeNew = scenario.Hub.Position;
        scenario.Hub.Publish(HubScenario.Run("new"));

        // Act
        var oldestKept = scenario.Hub.ChangedSince(afterOld + 1, [HubScenario.Run("new")]);
        var jobsOnly = scenario.Hub.ChangedSince(afterOld + 1, [HubScenario.Run("old")]);
        var overwritten = scenario.Hub.ChangedSince(beforeNew, [HubScenario.Run("old")]);
        var forgotten = scenario.Hub.ChangedSince(afterOld, [HubScenario.Run("old")]);

        // Assert
        oldestKept.ShouldBeTrue("the three newest signals are remembered");
        jobsOnly.ShouldBeFalse("the slot of the forgotten signal now holds a newer one");
        overwritten.ShouldBeFalse();
        forgotten.ShouldBeTrue("one signal after that position is no longer remembered");
    }

    [Fact]
    public async Task A_check_while_another_thread_publishes_neither_throws_nor_misses_what_was_published_before_it()
    {
        // Arrange
        const int published = 20_000;
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = HubScenario.WithHistoryCapacity(8);
        ChangeTopic[] read = [HubScenario.Run("1")];
        var publisher = Task.Run(
            () =>
            {
                for (var index = 0; index < published; index++)
                {
                    scenario.Hub.Publish(HubScenario.Run("1"));
                    scenario.Hub.PublishCatchUp();
                }
            },
            ct);

        // Act
        var missed = 0;
        while (!publisher.IsCompleted)
        {
            var before = scenario.Hub.Position;
            scenario.Hub.Publish(HubScenario.AllRuns);
            missed += scenario.Hub.ChangedSince(before, read) ? 0 : 1;
        }

        await publisher;

        // Assert
        missed.ShouldBe(0);
        scenario.Hub.Position.ShouldBeGreaterThanOrEqualTo(2L * published);
    }

    [Fact]
    public async Task A_check_refuses_what_a_subscription_refuses()
    {
        // Arrange
        await using var scenario = HubScenario.Started();
        Func<object?> withoutTopics = () => scenario.Hub.ChangedSince(0, []);
        Func<object?> unconfigured = () => scenario.Hub.ChangedSince(0, [new ChangeTopic("orders")]);
        Func<object?> negative = () => scenario.Hub.ChangedSince(-1, [HubScenario.AllRuns]);

        // Act
        var noTopics = withoutTopics.ShouldThrow<ArgumentException>();
        var unknownChannel = unconfigured.ShouldThrow<ArgumentException>();
        var negativePosition = negative.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        noTopics.ParamName.ShouldBe("topics");
        unknownChannel.ParamName.ShouldBe("topics");
        unknownChannel.Message.ShouldContain("orders", StringComparison.Ordinal);
        negativePosition.ParamName.ShouldBe("position");
    }

    [Fact]
    public async Task A_disposed_hub_still_answers_for_the_signals_it_received()
    {
        // Arrange
        var scenario = HubScenario.Started();
        scenario.Hub.Publish(HubScenario.Run("1"));
        await scenario.Hub.DisposeAsync();

        // Act
        var changed = scenario.Hub.ChangedSince(0, [HubScenario.AllRuns]);
        var current = scenario.Hub.ChangedSince(scenario.Hub.Position, [HubScenario.AllRuns]);

        // Assert
        changed.ShouldBeTrue();
        current.ShouldBeFalse();
    }

    [Fact]
    public void A_hub_that_could_remember_nothing_is_refused()
    {
        // Arrange
        Func<object?> create = static () => new ChangeSignalHub(["runs"], new RecordingLogger<ChangeSignalHub>(), 1, 0);

        // Act
        var exception = create.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("signalHistoryCapacity");
    }
}
