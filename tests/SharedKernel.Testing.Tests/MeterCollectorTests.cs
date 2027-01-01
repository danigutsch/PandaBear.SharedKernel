using System.Diagnostics.Metrics;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests collecting measurements of every numeric type, observable instruments and meters of a host's factory.</summary>
[TestScope(TestScope.Unit)]
public sealed class MeterCollectorTests
{
    private static readonly string[] Names = ["i", "s", "b", "f", "d"];

    [Fact]
    public void A_collector_records_long_and_double_measurements_of_the_meters_it_creates()
    {
        // Arrange
        using var collector = new MeterCollector();
        using var meter = collector.Create(new MeterOptions("test.meter"));
        var counter = meter.CreateCounter<long>("test.count");
        var histogram = meter.CreateHistogram<double>("test.duration");

        // Act
        counter.Add(2, new KeyValuePair<string, object?>("kind", "a"));
        counter.Add(3, new KeyValuePair<string, object?>("kind", "b"));
        histogram.Record(1.5);

        // Assert
        collector.Sum("test.count").ShouldBe(5);
        collector.Sum("test.count", "kind", "b").ShouldBe(3);
        collector.MeasurementsOf("test.duration").ShouldHaveSingleItem().Value.ShouldBe(1.5);
        collector.Last("test.count").Tags["kind"].ShouldBe("b");
        collector.Last("test.count").MeterName.ShouldBe("test.meter");
        collector.TagNames("test.count").ShouldBe(["kind"]);
        collector.Measurements.Count.ShouldBe(3);
    }

    [Fact]
    public void A_collector_records_the_smaller_numeric_types()
    {
        // Arrange
        using var collector = new MeterCollector();
        using var meter = collector.Create(new MeterOptions("test.types"));

        // Act
        meter.CreateCounter<int>("i").Add(1);
        meter.CreateCounter<short>("s").Add(2);
        meter.CreateCounter<byte>("b").Add(3);
        meter.CreateHistogram<float>("f").Record(4.5f);
        meter.CreateCounter<decimal>("d").Add(5.25m);

        // Assert
        Names.Select(name => collector.Sum(name)).ShouldBe([1, 2, 3, 4.5, 5.25]);
    }

    [Fact]
    public void Observable_instruments_are_recorded_when_the_collector_is_asked_to_observe()
    {
        // Arrange
        using var collector = new MeterCollector();
        using var meter = collector.Create(new MeterOptions("test.observable"));
        var value = 7;
        meter.CreateObservableGauge("test.gauge", () => value);

        // Act
        collector.RecordObservableInstruments();
        value = 9;
        collector.RecordObservableInstruments();

        // Assert
        collector.MeasurementsOf("test.gauge").Select(measurement => measurement.Value).ShouldBe([7, 9]);
    }

    [Fact]
    public void An_attached_collector_records_only_the_meters_of_the_hosts_factory_and_the_chosen_instruments()
    {
        // Arrange
        using var host = new MeterCollector();
        using var other = new MeterCollector();
        using var observer = MeterCollector.Attach(host, "host.meter", instrument => instrument.Name != "ignored");
        using var hostMeter = host.Create(new MeterOptions("host.meter"));
        using var otherHostMeter = host.Create(new MeterOptions("other.meter"));
        using var foreignMeter = other.Create(new MeterOptions("host.meter"));

        // Act
        hostMeter.CreateCounter<long>("seen").Add(1);
        hostMeter.CreateCounter<long>("ignored").Add(1);
        otherHostMeter.CreateCounter<long>("seen").Add(10);
        foreignMeter.CreateCounter<long>("seen").Add(100);

        // Assert
        observer.Measurements.ShouldHaveSingleItem().Value.ShouldBe(1);
        host.Measurements.Count.ShouldBe(3);
    }

    [Fact]
    public void A_listening_collector_records_a_meter_by_name_whichever_scope_created_it()
    {
        // Arrange
        using var meter = new Meter("test.global.meter");
        using var listener = MeterCollector.Listen("test.global.meter");

        // Act
        meter.CreateCounter<long>("global.count").Add(4);

        // Assert
        listener.Sum("global.count").ShouldBe(4);
    }

    [Fact]
    public void An_attached_collector_creates_meters_in_the_scope_of_the_attached_factory()
    {
        // Arrange
        using var host = new MeterCollector();
        using var observer = MeterCollector.Attach(host);

        // Act
        using var meter = observer.Create(new MeterOptions("scoped.meter"));

        // Assert
        meter.Scope.ShouldBeSameAs(host);
    }

    [Fact]
    public void Last_fails_for_an_instrument_without_measurements()
    {
        // Arrange
        using var collector = new MeterCollector();

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => collector.Last("none"));
    }

    [Fact]
    public void ThrowOnMeasurement_surfaces_the_listener_failure_to_the_recording_code()
    {
        // Arrange
        using var collector = new MeterCollector();
        using var meter = collector.Create(new MeterOptions("test.failure"));
        var counter = meter.CreateCounter<long>("test.failing");
        collector.ThrowOnMeasurement = true;
        Action record = () => counter.Add(1);

        // Act, Assert
        record.ShouldThrow<InvalidOperationException>().Message.ShouldBe(MeterCollector.ListenerFailureMessage);
    }

    [Fact]
    public void Factories_reject_missing_arguments()
    {
        // Arrange
        Func<object> attach = () => MeterCollector.Attach(null!);
        Func<object> listen = () => MeterCollector.Listen(" ");

        // Act, Assert
        attach.ShouldThrow<ArgumentNullException>();
        listen.ShouldThrow<ArgumentException>();
    }
}
