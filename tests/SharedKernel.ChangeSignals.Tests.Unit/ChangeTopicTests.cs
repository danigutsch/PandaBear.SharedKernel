namespace SharedKernel.ChangeSignals.Tests.Unit;

/// <summary>Tests what a topic and a signal accept and how they compare.</summary>
public sealed class ChangeTopicTests
{
    [Fact]
    public void A_topic_without_a_key_names_the_whole_channel()
    {
        // Act
        var topic = new ChangeTopic("runs");

        // Assert
        topic.Channel.ShouldBe("runs");
        topic.Key.ShouldBeNull();
    }

    [Fact]
    public void Topics_with_the_same_channel_and_key_are_equal()
    {
        // Arrange
        var left = new ChangeTopic("runs", "42");
        var right = new ChangeTopic("runs", "42");

        // Act
        var areEqual = left == right;

        // Assert
        areEqual.ShouldBeTrue();
        left.ShouldNotBe(new ChangeTopic("runs", "43"));
        left.ShouldNotBe(new ChangeTopic("runs"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_channel_is_refused(string channel)
    {
        // Arrange
        Func<object?> act = () => new ChangeTopic(channel);

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("channel");
    }

    [Fact]
    public void An_empty_key_is_refused_because_no_key_already_means_every_key()
    {
        // Arrange
        Func<object?> act = () => new ChangeTopic("runs", "");

        // Act
        var exception = act.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("key");
    }

    [Fact]
    public void A_change_carries_its_topic_and_a_catch_up_carries_none()
    {
        // Arrange
        var topic = new ChangeTopic("runs", "42");

        // Act
        var change = ChangeSignal.Changed(topic);

        // Assert
        change.IsCatchUp.ShouldBeFalse();
        change.Topic.ShouldBe(topic);
        change.ShouldBe(ChangeSignal.Changed(new ChangeTopic("runs", "42")));
        ChangeSignal.CatchUp.IsCatchUp.ShouldBeTrue();
        ChangeSignal.CatchUp.Topic.ShouldBeNull();
    }
}
