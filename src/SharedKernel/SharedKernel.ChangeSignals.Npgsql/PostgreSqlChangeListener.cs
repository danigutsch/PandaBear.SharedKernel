using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using SharedKernel.CodeAnalysis;
using SharedKernel.Scheduling;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>
/// Listens for PostgreSQL notices on one connection and publishes each as a change signal. After every connect, the first
/// included, it publishes a catch-up, because notices sent while it was not listening are lost.
/// </summary>
/// <remarks>
/// A failure to connect and a lost connection never end the service or the host: the listener waits with a capped,
/// jittered backoff and connects again. Only the shutdown of the host ends it.
/// </remarks>
public sealed class PostgreSqlChangeListener : BackgroundService
{
    private const double ReconnectJitter = 0.5;
    private const string NoSqlState = "none";

    private readonly string[] channels;
    private readonly TimeSpan waitTimeout;
    private readonly TimeSpan reconnectBaseDelay;
    private readonly TimeSpan reconnectMaxDelay;
    private readonly ChangeSignalHub hub;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<PostgreSqlChangeListener> logger;
    private readonly Func<double>? jitterRandom;
    private readonly NpgsqlDataSource dataSource;
    private readonly ChangeListenerTelemetry telemetry;

    /// <summary>Creates the listener. It connects when the host starts it.</summary>
    /// <param name="options">The connection string, the channels and the timings.</param>
    /// <param name="hub">The hub that receives the signals; it must be configured with every channel of <paramref name="options"/>.</param>
    /// <param name="timeProvider">The clock that times the delay between two attempts to connect.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="meterFactory">The meter factory of the host, or <see langword="null"/> for a meter of the listener's own.</param>
    /// <param name="jitterRandom">
    /// Returns the next random value between zero and one for the jitter of a reconnect delay, or <see langword="null"/> for
    /// the system's random number generator. A test passes a fixed value.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are incomplete or out of range, or <paramref name="hub"/> lacks a channel.</exception>
    public PostgreSqlChangeListener(
        PostgreSqlChangeSignalOptions options,
        ChangeSignalHub hub,
        TimeProvider timeProvider,
        ILogger<PostgreSqlChangeListener> logger,
        IMeterFactory? meterFactory = null,
        Func<double>? jitterRandom = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        options.Validate();

        channels = [.. options.Channels];
        if (channels.Except(hub.Channels, StringComparer.Ordinal).Any())
        {
            throw new ArgumentException("The hub is not configured with every channel of the options.", nameof(hub));
        }

        waitTimeout = options.WaitTimeout;
        reconnectBaseDelay = options.ReconnectBaseDelay;
        reconnectMaxDelay = options.ReconnectMaxDelay;
        this.hub = hub;
        this.timeProvider = timeProvider;
        this.logger = logger;
        this.jitterRandom = jitterRandom;

        // WHY: The connection only waits, so nothing but a keepalive notices that it died; and it is the only connection, so a pool would keep nothing.
        var connectionString = options.ParseConnectionString();
        connectionString.KeepAlive = (int)Math.Ceiling(options.Keepalive.TotalSeconds);
        connectionString.Pooling = false;
        dataSource = new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
        telemetry = new ChangeListenerTelemetry(meterFactory);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        dataSource.Dispose();
        telemetry.Dispose();
        base.Dispose();
    }

    /// <inheritdoc />
    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "Every ordinary failure leads to a reconnect; an exception that escapes would stop the host.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            Exception failure;
            try
            {
                var connection = await dataSource.OpenConnectionAsync(stoppingToken).ConfigureAwait(false);
                await using (connection.ConfigureAwait(false))
                {
                    connection.Notification += Publish;
                    await Listen(connection, stoppingToken).ConfigureAwait(false);
                    failures = 0;
                    hub.PublishCatchUp();
                    telemetry.CatchUps.Add(1);
                    ChangeListenerLog.Connected(logger, channels.Length);

                    while (true)
                    {
                        _ = await connection.WaitAsync(waitTimeout, stoppingToken).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception exception) when (FailureFilter.CanReport(exception))
            {
                failure = exception;
            }

            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            var delay = jitterRandom is null
                ? Backoff.Delay(reconnectBaseDelay, reconnectMaxDelay, failures, ReconnectJitter)
                : Backoff.Delay(reconnectBaseDelay, reconnectMaxDelay, failures, ReconnectJitter, jitterRandom);
            failures = failures == int.MaxValue ? failures : failures + 1;
            var errorType = failure.GetType().FullName ?? failure.GetType().Name;
            telemetry.Reconnects.Add(1, new KeyValuePair<string, object?>(ChangeListenerTelemetry.TagErrorType, errorType));
            ChangeListenerLog.Disconnected(logger, errorType, (failure as PostgresException)?.SqlState ?? NoSqlState, failures, delay);

            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "LISTEN takes no parameter; the channel is a validated identifier and is quoted.")]
    private async Task Listen(NpgsqlConnection connection, CancellationToken ct)
    {
        foreach (var channel in channels)
        {
            var command = new NpgsqlCommand($"LISTEN \"{channel}\"", connection);
            await using (command.ConfigureAwait(false))
            {
                _ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private void Publish(object sender, NpgsqlNotificationEventArgs notice)
    {
        telemetry.Notices.Add(1, new KeyValuePair<string, object?>(ChangeListenerTelemetry.TagChannel, notice.Channel));
        hub.Publish(new ChangeTopic(notice.Channel, notice.Payload.Length == 0 ? null : notice.Payload));
    }
}
