namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests PostgreSqlConnectionPoolOptions, which bounds and names the connection pool a connection string asks for.</summary>
public sealed class PostgreSqlConnectionPoolOptionsTests
{
    private const string ServerConnectionString = "Host=db.test;Port=5433;Username=tester;Database=fixture;Timeout=7";

    [Fact]
    public void Applying_the_options_bounds_and_names_the_pool_and_keeps_every_other_setting()
    {
        // Arrange
        var options = new PostgreSqlConnectionPoolOptions
        {
            MaximumPoolSize = 3,
            ConnectionIdleLifetime = TimeSpan.FromSeconds(15),
            ConnectionPruningInterval = TimeSpan.FromSeconds(5),
            ApplicationName = "app-stack-system",
        };

        // Act
        var bounded = new NpgsqlConnectionStringBuilder(options.ApplyTo(ServerConnectionString));

        // Assert
        bounded.MaxPoolSize.ShouldBe(3);
        bounded.ConnectionIdleLifetime.ShouldBe(15);
        bounded.ConnectionPruningInterval.ShouldBe(5);
        bounded.ApplicationName.ShouldBe("app-stack-system");
        bounded.Host.ShouldBe("db.test");
        bounded.Port.ShouldBe(5433);
        bounded.Username.ShouldBe("tester");
        bounded.Database.ShouldBe("fixture");
        bounded.Timeout.ShouldBe(7);
    }

    [Fact]
    public void Options_that_are_not_set_leave_the_connection_string_settings_alone()
    {
        // Arrange
        var options = new PostgreSqlConnectionPoolOptions { ApplicationName = "app-tests" };
        var expected = new NpgsqlConnectionStringBuilder("Host=db.test;Maximum Pool Size=9;Connection Idle Lifetime=60");

        // Act
        var bounded = new NpgsqlConnectionStringBuilder(options.ApplyTo(expected.ConnectionString));

        // Assert
        bounded.MaxPoolSize.ShouldBe(9, "an option that is not set keeps the value the connection string has");
        bounded.ConnectionIdleLifetime.ShouldBe(60);
        bounded.ConnectionPruningInterval.ShouldBe(new NpgsqlConnectionStringBuilder().ConnectionPruningInterval);
        bounded.ApplicationName.ShouldBe("app-tests");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_maximum_pool_size_below_one_is_refused(int size)
    {
        // Arrange
        Action create = () => _ = new PostgreSqlConnectionPoolOptions { MaximumPoolSize = size };

        // Act
        var refused = create.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        refused.ParamName.ShouldBe("value");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.5)]
    public void An_idle_lifetime_or_pruning_interval_that_is_not_a_positive_whole_number_of_seconds_is_refused(double seconds)
    {
        // Arrange
        var duration = TimeSpan.FromSeconds(seconds);
        Action idle = () => _ = new PostgreSqlConnectionPoolOptions { ConnectionIdleLifetime = duration };
        Action pruning = () => _ = new PostgreSqlConnectionPoolOptions { ConnectionPruningInterval = duration };

        // Act
        var idleRefused = idle.ShouldThrow<ArgumentOutOfRangeException>();
        var pruningRefused = pruning.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        idleRefused.ParamName.ShouldBe("value");
        pruningRefused.ParamName.ShouldBe("value");
    }

    [Fact]
    public void A_blank_application_name_is_refused()
    {
        // Arrange
        Action create = () => _ = new PostgreSqlConnectionPoolOptions { ApplicationName = " " };

        // Act
        var refused = create.ShouldThrow<ArgumentException>();

        // Assert
        refused.ParamName.ShouldBe("value");
    }

    [Fact]
    public void An_idle_lifetime_shorter_than_the_pruning_interval_is_refused_when_applied()
    {
        // Arrange
        var options = new PostgreSqlConnectionPoolOptions { ConnectionIdleLifetime = TimeSpan.FromSeconds(5) };
        Action apply = () => _ = options.ApplyTo("Host=db.test;Connection Pruning Interval=10");

        // Act
        var refused = apply.ShouldThrow<ArgumentException>();

        // Assert
        refused.Message.ShouldContain("pruning interval", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Applying_the_options_never_repeats_the_password_in_a_refusal()
    {
        // Arrange
        var options = new PostgreSqlConnectionPoolOptions { ConnectionIdleLifetime = TimeSpan.FromSeconds(5) };
        Action apply = () => _ = options.ApplyTo("Host=db.test;Password=not-a-real-secret;Connection Pruning Interval=10");

        // Act
        var refused = apply.ShouldThrow<ArgumentException>();

        // Assert
        refused.Message.ShouldNotContain("not-a-real-secret", StringComparison.Ordinal);
    }
}
