using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Tests the defaults and the validation of the listener options.</summary>
public sealed class PostgreSqlChangeSignalOptionsTests
{
    [Fact]
    public void The_defaults_are_a_keepalive_of_30_seconds_and_a_backoff_from_one_second_to_30_seconds()
    {
        // Act
        var options = new PostgreSqlChangeSignalOptions();

        // Assert
        options.Keepalive.ShouldBe(TimeSpan.FromSeconds(30));
        options.WaitTimeout.ShouldBe(TimeSpan.FromMinutes(1));
        options.ReconnectBaseDelay.ShouldBe(TimeSpan.FromSeconds(1));
        options.ReconnectMaxDelay.ShouldBe(TimeSpan.FromSeconds(30));
        options.SubscriberQueueCapacity.ShouldBe(64);
        options.Channels.ShouldBeEmpty();
        options.ConnectionString.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("this is not a connection string")]
    [InlineData("Host=db.invalid;NoSuchSetting=1")]
    [InlineData("Host=db.invalid;Port=not-a-port-5f1c")]
    public void A_missing_or_malformed_connection_string_is_refused_without_repeating_it(string connectionString)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.ConnectionString = connectionString);

        // Assert
        var failure = act.ShouldThrow<ArgumentException>();
        failure.ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.ConnectionString));
        failure.InnerException.ShouldBeNull();
        failure.Message.ShouldNotContain("db.invalid", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("5f1c", StringComparison.Ordinal);
    }

    [Fact]
    public void No_channel_is_refused()
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(static options => options.Channels.Clear());

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.Channels));
    }

    [Theory]
    [InlineData("Runs")]
    [InlineData("run-changes")]
    [InlineData("")]
    [InlineData("runs")]
    public void A_channel_that_is_mixed_case_malformed_or_listed_twice_is_refused(string channel)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.Channels.Add(channel));

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.Channels));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue + 1L)]
    public void A_keepalive_that_is_negative_or_too_long_is_refused(long seconds)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.Keepalive = TimeSpan.FromSeconds(seconds));

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.Keepalive));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void A_keepalive_of_zero_or_of_the_longest_time_is_accepted(int seconds)
    {
        // Act
        var services = ListenerRegistration.With(options => options.Keepalive = TimeSpan.FromSeconds(seconds));

        // Assert
        services.ShouldContain(static descriptor => descriptor.ServiceType == typeof(PostgreSqlChangeSignalOptions));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue + 1L)]
    public void A_wait_timeout_that_is_not_positive_or_too_long_is_refused(long milliseconds)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.WaitTimeout = TimeSpan.FromMilliseconds(milliseconds));

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.WaitTimeout));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void A_wait_timeout_at_either_bound_is_accepted(int milliseconds)
    {
        // Act
        var services = ListenerRegistration.With(options => options.WaitTimeout = TimeSpan.FromMilliseconds(milliseconds));

        // Assert
        services.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_backoff_base_that_is_not_positive_is_refused(int seconds)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.ReconnectBaseDelay = TimeSpan.FromSeconds(seconds));

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.ReconnectBaseDelay));
    }

    [Fact]
    public void A_backoff_cap_below_the_base_is_refused_and_one_equal_to_it_is_accepted()
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(static options =>
        {
            options.ReconnectBaseDelay = TimeSpan.FromSeconds(2);
            options.ReconnectMaxDelay = TimeSpan.FromSeconds(1);
        });
        var equal = ListenerRegistration.With(static options =>
        {
            options.ReconnectBaseDelay = TimeSpan.FromSeconds(2);
            options.ReconnectMaxDelay = TimeSpan.FromSeconds(2);
        });

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.ReconnectMaxDelay));
        equal.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_subscriber_queue_capacity_below_one_is_refused(int capacity)
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(options => options.SubscriberQueueCapacity = capacity);

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.SubscriberQueueCapacity));
    }

    [Fact]
    public void A_listener_refuses_a_hub_that_lacks_one_of_its_channels()
    {
        // Arrange
        var options = new PostgreSqlChangeSignalOptions { ConnectionString = ListenerRegistration.ConnectionString };
        options.Channels.Add("runs");
        options.Channels.Add("jobs");
        using var hub = new ChangeSignalHub(["runs"], NullLogger<ChangeSignalHub>.Instance);

        // Act
        Action act = () => new PostgreSqlChangeListener(options, hub, TimeProvider.System, NullLogger<PostgreSqlChangeListener>.Instance).Dispose();

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe("hub");
    }

    [Fact]
    public void A_listener_validates_options_that_no_registration_checked()
    {
        // Arrange
        var options = new PostgreSqlChangeSignalOptions { ConnectionString = ListenerRegistration.ConnectionString };
        using var hub = new ChangeSignalHub(["runs"], NullLogger<ChangeSignalHub>.Instance);

        // Act
        Action act = () => new PostgreSqlChangeListener(options, hub, TimeProvider.System, NullLogger<PostgreSqlChangeListener>.Instance).Dispose();

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.Channels));
    }

    [Fact]
    public void A_listener_refuses_missing_arguments()
    {
        // Arrange
        var options = new PostgreSqlChangeSignalOptions();
        ListenerRegistration.Valid(options);
        using var hub = new ChangeSignalHub(["runs"], NullLogger<ChangeSignalHub>.Instance);
        var logger = NullLogger<PostgreSqlChangeListener>.Instance;

        // Act
        Action noOptions = () => new PostgreSqlChangeListener(null!, hub, TimeProvider.System, logger).Dispose();
        Action noHub = () => new PostgreSqlChangeListener(options, null!, TimeProvider.System, logger).Dispose();
        Action noClock = () => new PostgreSqlChangeListener(options, hub, null!, logger).Dispose();
        Action noLogger = () => new PostgreSqlChangeListener(options, hub, TimeProvider.System, null!).Dispose();

        // Assert
        noOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("options");
        noHub.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("hub");
        noClock.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("timeProvider");
        noLogger.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("logger");
    }
}
