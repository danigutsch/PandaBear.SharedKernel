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
    private readonly IChangeListenerConnection connection;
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
        : this(options, hub, timeProvider, logger, meterFactory, jitterRandom, static validated => new NpgsqlChangeListenerConnection(validated))
    {
    }

    /// <summary>Creates the listener on a connection of the caller's making, so that a test runs the reconnect loop without a database.</summary>
    /// <param name="options">The connection string, the channels and the timings.</param>
    /// <param name="hub">The hub that receives the signals; it must be configured with every channel of <paramref name="options"/>.</param>
    /// <param name="timeProvider">The clock that times the delay between two attempts to connect.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="meterFactory">The meter factory of the host, or <see langword="null"/> for a meter of the listener's own.</param>
    /// <param name="jitterRandom">The source of the jitter, or <see langword="null"/> for the system's random number generator.</param>
    /// <param name="connect">Creates the connection from the validated options. The listener disposes it.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are incomplete or out of range, or <paramref name="hub"/> lacks a channel.</exception>
    internal PostgreSqlChangeListener(
        PostgreSqlChangeSignalOptions options,
        ChangeSignalHub hub,
        TimeProvider timeProvider,
        ILogger<PostgreSqlChangeListener> logger,
        IMeterFactory? meterFactory,
        Func<double>? jitterRandom,
        Func<PostgreSqlChangeSignalOptions, IChangeListenerConnection> connect)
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

        connection = connect(options);
        telemetry = new ChangeListenerTelemetry(meterFactory);
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        connection.Dispose();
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
            try
            {
                try
                {
                    await connection.Open(Publish, stoppingToken).ConfigureAwait(false);
                    failures = 0;
                    telemetry.CatchUps.Add(1);
                    ChangeListenerLog.Connected(logger, channels.Length);
                    hub.PublishCatchUp();

                    while (true)
                    {
                        await connection.Wait(waitTimeout, stoppingToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    await connection.Close().ConfigureAwait(false);
                }
            }
            catch (Exception failure) when (FailureFilter.CanReport(failure))
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                var delay = jitterRandom is null
                    ? Backoff.Delay(reconnectBaseDelay, reconnectMaxDelay, failures, ReconnectJitter)
                    : Backoff.Delay(reconnectBaseDelay, reconnectMaxDelay, failures, ReconnectJitter, jitterRandom);
                failures = NextFailureCount(failures);
                var errorType = failure.GetType().FullName ?? failure.GetType().Name;
                telemetry.Reconnects.Add(1, new KeyValuePair<string, object?>(ChangeListenerTelemetry.TagErrorType, errorType));
                ChangeListenerLog.Disconnected(logger, errorType, (failure as PostgresException)?.SqlState ?? NoSqlState, failures, delay);

                // WHY: A stop during the delay ends the delay without an exception, and the loop then ends at its condition.
                await Task.Delay(delay, timeProvider, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Counts one more failure and stays at the largest number, which the backoff still accepts.</summary>
    /// <param name="failures">The failures since the last successful connect.</param>
    /// <returns>The next count.</returns>
    internal static int NextFailureCount(int failures) => failures == int.MaxValue ? failures : failures + 1;

    private void Publish(string channel, string payload)
    {
        telemetry.Notices.Add(1, new KeyValuePair<string, object?>(ChangeListenerTelemetry.TagChannel, channel));
        hub.Publish(new ChangeTopic(channel, payload.Length == 0 ? null : payload));
    }
}
