using Microsoft.Extensions.Logging.Abstractions;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>
/// A listener on a connection without a database and on a clock that a test moves. It listens on <c>runs</c> and <c>jobs</c>,
/// waits 7 seconds for notices, and backs off from 100 to 300 milliseconds.
/// </summary>
internal sealed class ReconnectScenario : IAsyncDisposable
{
    private static readonly ChangeTopic End = new("test_end");

    private readonly ChangeSignalHub hub = new(["runs", "jobs", End.Channel], NullLogger<ChangeSignalHub>.Instance);
    private readonly SignalRecorder signals = new(End);
    private readonly MeterCollector meters = new();
    private readonly IDisposable subscription;

    private ReconnectScenario(Func<double>? jitterRandom)
    {
        var options = new PostgreSqlChangeSignalOptions
        {
            ConnectionString = ListenerRegistration.ConnectionString,
            WaitTimeout = TimeSpan.FromSeconds(7),
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(300),
        };
        options.Channels.Add("runs");
        options.Channels.Add("jobs");
        subscription = hub.Subscribe([new ChangeTopic("runs"), new ChangeTopic("jobs"), End], signals.Handle);
        Listener = new PostgreSqlChangeListener(options, hub, Time, Logger, meters, jitterRandom, _ => Connection);
    }

    /// <summary>Gets the listener.</summary>
    public PostgreSqlChangeListener Listener { get; }

    /// <summary>Gets the connection of the listener.</summary>
    public FakeListenerConnection Connection { get; } = new();

    /// <summary>Gets the clock of the listener.</summary>
    public ManualTimeProvider Time { get; } = new();

    /// <summary>Gets the logger of the listener.</summary>
    public RecordingLogger<PostgreSqlChangeListener> Logger { get; } = new();

    /// <summary>Creates a listener that is not started and whose jitter takes a quarter off every delay.</summary>
    /// <returns>The scenario.</returns>
    public static ReconnectScenario Stopped() => new(static () => 0.5);

    /// <summary>Creates a listener that is not started.</summary>
    /// <param name="jitterRandom">The source of the jitter, or null for the system's random number generator.</param>
    /// <returns>The scenario.</returns>
    public static ReconnectScenario Stopped(Func<double>? jitterRandom) => new(jitterRandom);

    /// <summary>Starts the listener.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that ends when the loop of the listener runs.</returns>
    public async Task Start(CancellationToken ct) => await Listener.StartAsync(ct);

    /// <summary>Waits until the listener tried to open its connection <paramref name="count"/> times.</summary>
    /// <param name="count">The number of attempts to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that fails when the listener ends first.</returns>
    public async Task Opening(int count, CancellationToken ct) => await Unless(Connection.Opening(count, ct));

    /// <summary>Waits until the listener began <paramref name="count"/> waits for notices.</summary>
    /// <param name="count">The number of waits to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that fails when the listener ends first.</returns>
    public async Task Waiting(int count, CancellationToken ct) => await Unless(Connection.Waiting(count, ct));

    /// <summary>Waits until the listener began <paramref name="count"/> delays before another attempt.</summary>
    /// <param name="count">The number of delays to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>All delays so far, in order. The task fails when the listener ends or opens its connection again without that delay.</returns>
    public async Task<IReadOnlyList<TimeSpan>> Delaying(int count, CancellationToken ct)
    {
        var delaying = Time.Started(count, ct);
        var first = await Task.WhenAny(delaying, Connection.Opening(count + 1, ct), Listener.ExecuteTask!);
        await first;
        return first == delaying
            ? Time.Delays()
            : throw new InvalidOperationException("The listener ended or opened its connection again before the delay the test waited for.");
    }

    /// <summary>Waits until the loop of the listener ended.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that fails as the loop failed, or when the listener begins a delay instead of ending.</returns>
    public async Task Ended(CancellationToken ct)
    {
        var delaying = Time.Started(Time.Delays().Count + 1, ct);
        var first = await Task.WhenAny(Listener.ExecuteTask!, delaying);
        await first;
        if (first == delaying)
        {
            throw new InvalidOperationException("The listener began a delay before another attempt instead of ending.");
        }
    }

    /// <summary>Returns the signals that the subscriber received from the listener up to now.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The signals as text; see <see cref="SignalRecorder.UntilMarker"/>.</returns>
    public async Task<IReadOnlyList<string>> Received(CancellationToken ct)
    {
        hub.Publish(End);
        return await signals.UntilMarker(ct);
    }

    /// <summary>Returns what the counters of the listener recorded.</summary>
    /// <returns>For each measurement, in order, the instrument name, its tags and the value, such as <c>name[tag=value] 1</c>.</returns>
    public IReadOnlyList<string> Counted() =>
    [
        .. meters.Measurements.Select(static measurement =>
            measurement.Instrument + string.Concat(measurement.Tags.Select(static tag => $"[{tag.Key}={tag.Value}]")) + $" {measurement.Value}"),
    ];

    /// <summary>Returns the records of one log event with their properties as text.</summary>
    /// <param name="eventName">The event name.</param>
    /// <returns>For each record, its level, its event ID and its properties without the message template.</returns>
    public IReadOnlyList<string> Logged(string eventName) =>
    [
        .. Logger.Records
            .Where(record => record.EventId.Name == eventName)
            .Select(static record => $"{record.Level} {record.EventId.Id} " + string.Join(
                ", ",
                record.State.Where(static property => property.Key is not "{OriginalFormat}").Select(static property => $"{property.Key}={property.Value}"))),
    ];

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Listener.StopAsync(stop.Token);
        Listener.Dispose();
        subscription.Dispose();
        await hub.DisposeAsync();
        meters.Dispose();
    }

    private async Task Unless(Task reached)
    {
        var first = await Task.WhenAny(reached, Listener.ExecuteTask!);
        await first;
        if (first != reached)
        {
            throw new InvalidOperationException("The listener ended before the test reached the place it waited for.");
        }
    }
}
