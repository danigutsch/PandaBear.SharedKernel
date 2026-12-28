namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// Tests for Backoff: exact capped doubling, large attempt numbers, the jitter range, and argument validation.
/// </summary>
public sealed class BackoffTests
{
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(8, 256)]
    [InlineData(9, 300)]
    [InlineData(62, 300)]
    [InlineData(63, 300)]
    [InlineData(64, 300)]
    [InlineData(int.MaxValue, 300)]
    public void Doubles_the_base_delay_for_each_attempt_up_to_the_cap(int attempt, int expectedSeconds)
    {
        // Act
        var delay = Backoff.Delay(OneSecond, FiveMinutes, attempt);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public void Keeps_a_delay_that_is_not_a_whole_number_of_seconds_exact()
    {
        // Act
        var delay = Backoff.Delay(TimeSpan.FromTicks(3), TimeSpan.FromTicks(100), 5);

        // Assert
        delay.ShouldBe(TimeSpan.FromTicks(96));
    }

    [Fact]
    public void Returns_the_cap_when_the_largest_delays_would_overflow()
    {
        // Act
        var delay = Backoff.Delay(TimeSpan.MaxValue, TimeSpan.MaxValue, 1);

        // Assert
        delay.ShouldBe(TimeSpan.MaxValue);
    }

    [Theory]
    [InlineData(0.0, 0.0, 8.0)]
    [InlineData(0.0, 0.75, 8.0)]
    [InlineData(1.0, 0.0, 8.0)]
    [InlineData(1.0, 0.5, 4.0)]
    [InlineData(1.0, 1.0, 0.0)]
    [InlineData(0.5, 0.5, 6.0)]
    [InlineData(0.25, 1.0, 6.0)]
    public void Shortens_the_delay_by_the_jitter_share_of_the_random_value(double jitter, double random, double expectedSeconds)
    {
        // Act
        var delay = Backoff.Delay(OneSecond, FiveMinutes, 3, jitter, () => random);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Theory]
    [InlineData(-3.0, 8.0)]
    [InlineData(7.0, 4.0)]
    [InlineData(double.NaN, 8.0)]
    public void Keeps_the_jittered_delay_in_range_when_the_random_source_leaves_its_range(double random, double expectedSeconds)
    {
        // Act
        var delay = Backoff.Delay(OneSecond, FiveMinutes, 3, 0.5, () => random);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Fact]
    public void Jitters_the_capped_delay()
    {
        // Act
        var delay = Backoff.Delay(OneSecond, FiveMinutes, 40, 0.5, () => 0.5);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(225));
    }

    [Fact]
    public void Draws_its_own_random_value_within_the_jitter_range()
    {
        // Act
        var delays = Enumerable.Range(0, 200).Select(_ => Backoff.Delay(OneSecond, FiveMinutes, 3, 0.25)).ToArray();

        // Assert
        delays.ShouldAllSatisfy(delay => delay.ShouldBeInRange(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8)));
        delays.Distinct().Count().ShouldBeGreaterThan(1, "two hundred draws of a jittered delay are not all equal");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_a_base_delay_that_is_not_positive(int ticks)
    {
        // Arrange
        Action delay = () => _ = Backoff.Delay(TimeSpan.FromTicks(ticks), FiveMinutes, 0);

        // Act
        var exception = delay.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("baseDelay");
    }

    [Fact]
    public void Rejects_a_cap_below_the_base_delay()
    {
        // Arrange
        Action delay = () => _ = Backoff.Delay(FiveMinutes, OneSecond, 0);

        // Act
        var exception = delay.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("maxDelay");
    }

    [Fact]
    public void Rejects_a_negative_attempt()
    {
        // Arrange
        Action delay = () => _ = Backoff.Delay(OneSecond, FiveMinutes, -1);

        // Act
        var exception = delay.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("attempt");
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Rejects_a_jitter_outside_zero_to_one(double jitter)
    {
        // Arrange
        Action delay = () => _ = Backoff.Delay(OneSecond, FiveMinutes, 0, jitter, () => 0.5);

        // Act
        var exception = delay.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("jitter");
    }

    [Fact]
    public void Rejects_a_missing_random_source()
    {
        // Arrange
        Action delay = () => _ = Backoff.Delay(OneSecond, FiveMinutes, 0, 0.5, null!);

        // Act
        var exception = delay.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("random");
    }
}
