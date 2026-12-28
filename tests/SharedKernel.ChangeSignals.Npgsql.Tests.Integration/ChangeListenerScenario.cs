using System.Diagnostics.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>A started listener on the database of a test, with a subscriber that records every signal of its channels.</summary>
internal sealed class ChangeListenerScenario : IAsyncDisposable
{
    /// <summary>The application name of the listener's connection, by which a test finds its server process.</summary>
    public const string ApplicationName = "change-listener-under-test";

    /// <summary>A password that no server accepts, to search the logs for.</summary>
    public const string UnusedPassword = "pw-4f9d2c7a-must-not-be-logged";

    private readonly NpgsqlDataSource dataSource;
    private readonly ChangeSignalHub hub;
    private readonly IDisposable subscription;
    private readonly SignalRecorder signals = new();

    private ChangeListenerScenario(NpgsqlDataSource dataSource, PostgreSqlChangeSignalOptions options, TimeProvider timeProvider, IMeterFactory? meterFactory)
    {
        this.dataSource = dataSource;
        hub = new ChangeSignalHub(options.Channels, new RecordingLogger<ChangeSignalHub>());
        subscription = hub.Subscribe([.. options.Channels.Select(static channel => new ChangeTopic(channel))], signals.Handle);
        Listener = new PostgreSqlChangeListener(options, hub, timeProvider, Logger, meterFactory, static () => 0.5);
    }

    /// <summary>Gets the listener.</summary>
    public PostgreSqlChangeListener Listener { get; }

    /// <summary>Gets the logger of the listener.</summary>
    public RecordingLogger<PostgreSqlChangeListener> Logger { get; } = new();

    /// <summary>Starts a listener on the channel <c>runs</c>, and on <paramref name="moreChannels"/>, and waits for the catch-up of its first connect.</summary>
    /// <param name="database">The test, for its database.</param>
    /// <param name="ct">The token of the test.</param>
    /// <param name="meterFactory">The meter factory, or null for a meter of the listener's own.</param>
    /// <param name="moreChannels">Channels to listen on besides <c>runs</c>.</param>
    /// <returns>The scenario, whose subscriber received exactly one catch-up.</returns>
    public static async Task<ChangeListenerScenario> Listening(
        (NpgsqlDataSource DataSource, string ConnectionString) database,
        CancellationToken ct,
        IMeterFactory? meterFactory = null,
        params string[] moreChannels)
    {
        var options = new PostgreSqlChangeSignalOptions
        {
            ConnectionString = new NpgsqlConnectionStringBuilder(database.ConnectionString) { ApplicationName = ApplicationName }.ConnectionString,
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(10),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(100),
            WaitTimeout = TimeSpan.FromMilliseconds(200),
        };
        options.Channels.Add("runs");
        foreach (var channel in moreChannels)
        {
            options.Channels.Add(channel);
        }

        var scenario = new ChangeListenerScenario(database.DataSource, options, TimeProvider.System, meterFactory);
        await scenario.Listener.StartAsync(ct);
        _ = await scenario.Received(1, ct);
        return scenario;
    }

    /// <summary>
    /// Starts a listener whose database does not answer: the server of the test on a port that nothing listens on. The
    /// delays between its attempts are recorded by <paramref name="time"/>.
    /// </summary>
    /// <param name="database">The test, for the host of its database.</param>
    /// <param name="closedPort">A port that refuses connections.</param>
    /// <param name="time">The clock that records the delays.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The scenario.</returns>
    public static async Task<ChangeListenerScenario> WithoutDatabase(
        (NpgsqlDataSource DataSource, string ConnectionString) database,
        int closedPort,
        RecordingTimeProvider time,
        CancellationToken ct)
    {
        var options = new PostgreSqlChangeSignalOptions
        {
            ConnectionString = new NpgsqlConnectionStringBuilder(database.ConnectionString) { Port = closedPort, Password = UnusedPassword }.ConnectionString,
            ReconnectBaseDelay = TimeSpan.FromMilliseconds(100),
            ReconnectMaxDelay = TimeSpan.FromMilliseconds(300),
        };
        options.Channels.Add("runs");
        var scenario = new ChangeListenerScenario(database.DataSource, options, time, meterFactory: null);
        await scenario.Listener.StartAsync(ct);
        return scenario;
    }

    /// <summary>Runs SQL on the database of the test, in its own transaction.</summary>
    /// <param name="sql">The SQL text.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The first column of the first row, or null.</returns>
    public async Task<object?> Run(string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        return await command.ExecuteScalarAsync(ct);
    }

    /// <summary>Sends a notice with the key <c>end</c> on the channel <c>runs</c>, which marks that everything before it has arrived.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>A task that ends when the notice is committed.</returns>
    public async Task End(CancellationToken ct) => _ = await Run("SELECT pg_notify('runs', 'end');", ct);

    /// <summary>Ends the server process of the listener's connection, as an administrator or a failover does.</summary>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The number of server processes ended.</returns>
    public async Task<long> TerminateListenerConnection(CancellationToken ct) => (long)(await Run(
        $"SELECT count(*) FROM (SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND application_name = '{ApplicationName}') AS ended;",
        ct))!;

    /// <summary>Waits until the subscriber received at least <paramref name="count"/> signals.</summary>
    /// <param name="count">The number of signals to wait for.</param>
    /// <param name="ct">The token of the test.</param>
    /// <returns>The signals received so far, as text; see <see cref="SignalRecorder.Received"/>.</returns>
    public async Task<IReadOnlyList<string>> Received(int count, CancellationToken ct) => await signals.Received(count, ct);

    /// <summary>Returns the records of one log event with their properties as text.</summary>
    /// <param name="eventName">The event name.</param>
    /// <returns>For each record, its level, its event id and its properties without the message template.</returns>
    public IReadOnlyList<string> Logged(string eventName) =>
    [
        .. Logger.Records
            .Where(record => record.EventId.Name == eventName)
            .Select(static record => $"{record.Level} {record.EventId.Id} " + string.Join(
                ", ",
                record.State.Where(static property => property.Key is not "{OriginalFormat}" and not "RetryDelay").Select(static property => $"{property.Key}={property.Value}"))),
    ];

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Listener.StopAsync(stop.Token);
        Listener.Dispose();
        subscription.Dispose();
        await hub.DisposeAsync();
    }
}
