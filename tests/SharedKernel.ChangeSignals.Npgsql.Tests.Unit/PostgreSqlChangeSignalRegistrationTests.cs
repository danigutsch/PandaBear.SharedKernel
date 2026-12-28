using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Tests the registration of the listener.</summary>
public sealed class PostgreSqlChangeSignalRegistrationTests
{
    [Fact]
    public async Task The_registration_adds_the_hub_the_contract_the_clock_and_the_listener()
    {
        // Arrange
        var services = new ServiceCollection();
        _ = services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        _ = services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        // Act
        _ = services.AddPostgreSqlChangeSignals(static options =>
        {
            options.ConnectionString = ListenerRegistration.ConnectionString;
            options.Channels.Add("runs");
            options.Channels.Add("run_events");
        });
        await using var provider = services.BuildServiceProvider();

        // Assert
        var hub = provider.GetRequiredService<ChangeSignalHub>();
        hub.Channels.ShouldBeEquivalentTo("runs", "run_events");
        provider.GetRequiredService<IChangeSignals>().ShouldBeSameAs(hub);
        provider.GetRequiredService<TimeProvider>().ShouldBeSameAs(TimeProvider.System);
        _ = provider.GetServices<IHostedService>().ShouldHaveSingleItem().ShouldBeOfType<PostgreSqlChangeListener>();
    }

    [Fact]
    public void The_registration_keeps_the_clock_of_the_host()
    {
        // Arrange
        var clock = new FixedTimeProvider();
        var services = new ServiceCollection();
        _ = services.AddSingleton<TimeProvider>(clock);

        // Act
        _ = services.AddPostgreSqlChangeSignals(ListenerRegistration.Valid);

        // Assert
        services.ShouldHaveSingleItem(static descriptor => descriptor.ServiceType == typeof(TimeProvider))
            .ImplementationInstance.ShouldBeSameAs(clock);
    }

    [Fact]
    public void The_registration_passes_the_queue_capacity_to_the_hub()
    {
        // Act
        Action act = () => _ = ListenerRegistration.With(static options => options.SubscriberQueueCapacity = 0);
        var services = ListenerRegistration.With(static options => options.SubscriberQueueCapacity = 1);

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe(nameof(PostgreSqlChangeSignalOptions.SubscriberQueueCapacity));
        services.ShouldContain(static descriptor => descriptor.ServiceType == typeof(ChangeSignalHub));
    }

    [Fact]
    public void A_second_registration_throws()
    {
        // Arrange
        var services = new ServiceCollection();
        _ = services.AddPostgreSqlChangeSignals(ListenerRegistration.Valid);

        // Act
        Action act = () => _ = services.AddPostgreSqlChangeSignals(ListenerRegistration.Valid);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe("The PostgreSQL change signals are already registered.");
    }

    [Fact]
    public void A_registration_next_to_in_memory_change_signals_throws_and_adds_nothing()
    {
        // Arrange
        var services = new ServiceCollection();
        _ = services.AddInMemoryChangeSignals(["runs"]);
        var before = services.Count;

        // Act
        Action act = () => _ = services.AddPostgreSqlChangeSignals(ListenerRegistration.Valid);

        // Assert
        _ = act.ShouldThrow<InvalidOperationException>();
        services.Count.ShouldBe(before);
    }

    [Fact]
    public void Invalid_options_add_nothing()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        Action act = () => _ = services.AddPostgreSqlChangeSignals(static _ => { });

        // Assert
        _ = act.ShouldThrow<ArgumentException>();
        services.ShouldBeEmpty();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        Action noServices = () => _ = PostgreSqlChangeSignalServiceCollectionExtensions.AddPostgreSqlChangeSignals(null!, ListenerRegistration.Valid);
        Action noConfigure = () => _ = services.AddPostgreSqlChangeSignals(null!);

        // Assert
        noServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
        noConfigure.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configure");
    }
}
