namespace SharedKernel.EventSourcing;

/// <summary>
/// Configures a <see cref="ProjectionRunner" /> and the polling host that drives it.
/// </summary>
/// <param name="Telemetry">The telemetry names and instruments of the bounded context.</param>
/// <param name="ServiceName">The stable, low-cardinality name of the polling service, such as <c>catalog-projections</c>.</param>
public sealed record ProjectionRunnerOptions(ProjectionTelemetry Telemetry, string ServiceName)
{
    /// <summary>Gets the number of events that each projection reads in one batch. The default is 100.</summary>
    public int BatchSize { get; init; } = 100;

    /// <summary>Gets the delay between polls once every projection has caught up. The default is five seconds.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Checks that every option has a usable value.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <see cref="Telemetry" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">Thrown when <see cref="ServiceName" /> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="BatchSize" /> or <see cref="PollInterval" /> is not positive.</exception>
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Telemetry);
        ArgumentException.ThrowIfNullOrWhiteSpace(ServiceName);
        ArgumentOutOfRangeException.ThrowIfLessThan(BatchSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(PollInterval, TimeSpan.Zero);
    }
}
