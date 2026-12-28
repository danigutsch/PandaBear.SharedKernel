using System.Diagnostics.Metrics;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Tests the meter and the counters that a listener creates, which need no database.</summary>
public sealed class PostgreSqlChangeListenerMeterTests
{
    [Fact]
    public void A_listener_creates_its_three_counters_with_these_names_units_and_descriptions()
    {
        // Arrange
        using var hub = ListenerRegistration.Hub();
        using var published = PublishedInstruments.Watching();
        using var listener = ListenerRegistration.Listener(hub, meterFactory: null);

        // Act
        var counters = published.Described();

        // Assert
        counters.ShouldBe(
        [
            "sharedkernel.changesignals.notices {notice}: Notices received from PostgreSQL and published as change signals.",
            "sharedkernel.changesignals.reconnects {reconnect}: Failed or lost listener connections that led to another attempt to connect.",
            "sharedkernel.changesignals.catchups {catchup}: Catch-up signals published after the listener connected.",
        ]);
        published.Instruments.ShouldAllSatisfy(static counter => counter.ShouldBeOfType<Counter<long>>());
    }

    [Fact]
    public void Without_a_meter_factory_a_listener_disposes_the_meter_of_its_own()
    {
        // Arrange
        using var hub = ListenerRegistration.Hub();
        using var published = PublishedInstruments.Watching();
        var listener = ListenerRegistration.Listener(hub, meterFactory: null);
        var enabledBefore = published.Instruments.Select(static counter => counter.Enabled).ToArray();

        // Act
        listener.Dispose();

        // Assert
        enabledBefore.ShouldBe([true, true, true]);
        published.Instruments.Select(static counter => counter.Enabled).ShouldBe([false, false, false], "a disposed meter stops its instruments");
        published.Instruments.ShouldAllSatisfy(static counter => counter.Meter.Scope.ShouldBeNull());
    }

    [Fact]
    public void With_a_meter_factory_the_counters_are_on_a_meter_of_the_host_that_the_listener_leaves_alone()
    {
        // Arrange
        using var hub = ListenerRegistration.Hub();
        using var factory = new MeterCollector();
        using var published = PublishedInstruments.Watching();
        var listener = ListenerRegistration.Listener(hub, factory);

        // Act
        listener.Dispose();

        // Assert
        published.Instruments.ShouldHaveCount(3);
        published.Instruments.ShouldAllSatisfy(counter => counter.Meter.Scope.ShouldBeSameAs(factory));
        published.Instruments.Select(static counter => counter.Enabled).ShouldBe([true, true, true], "the host disposes the meters of its factory");
    }
}
