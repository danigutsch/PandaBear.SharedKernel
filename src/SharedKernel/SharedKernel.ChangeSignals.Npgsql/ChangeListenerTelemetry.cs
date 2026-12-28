using System.Diagnostics.Metrics;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>The meter of the change listener and its counters.</summary>
internal sealed class ChangeListenerTelemetry : IDisposable
{
    /// <summary>The tag that carries the channel of a notice.</summary>
    public const string TagChannel = "sharedkernel.changesignals.channel";

    /// <summary>The semantic-convention tag that carries the full exception type name of a failure.</summary>
    public const string TagErrorType = "error.type";

    private readonly Meter meter;
    private readonly bool ownsMeter;

    /// <summary>Creates the counters on a meter of <paramref name="meterFactory"/>, or on a meter of its own without one.</summary>
    /// <param name="meterFactory">The meter factory of the host, which owns the meter it creates.</param>
    public ChangeListenerTelemetry(IMeterFactory? meterFactory)
    {
        ownsMeter = meterFactory is null;
        meter = meterFactory is null ? new Meter(PostgreSqlChangeSignalTelemetry.MeterName) : meterFactory.Create(new MeterOptions(PostgreSqlChangeSignalTelemetry.MeterName));
        Notices = meter.CreateCounter<long>(
            "sharedkernel.changesignals.notices",
            "{notice}",
            "Notices received from PostgreSQL and published as change signals.");
        Reconnects = meter.CreateCounter<long>(
            "sharedkernel.changesignals.reconnects",
            "{reconnect}",
            "Failed or lost listener connections that led to another attempt to connect.");
        CatchUps = meter.CreateCounter<long>(
            "sharedkernel.changesignals.catchups",
            "{catchup}",
            "Catch-up signals published after the listener connected.");
    }

    /// <summary>Counts received notices by channel.</summary>
    public Counter<long> Notices { get; }

    /// <summary>Counts failed or lost connections by error type.</summary>
    public Counter<long> Reconnects { get; }

    /// <summary>Counts the catch-ups published after a connect.</summary>
    public Counter<long> CatchUps { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (ownsMeter)
        {
            meter.Dispose();
        }
    }
}
