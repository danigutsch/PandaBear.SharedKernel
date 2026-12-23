using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// A destination of conversion events, such as the Google Analytics 4 Measurement Protocol. Register it with
/// <see cref="ConversionBuilder.AddTarget(Func{IServiceProvider, IConversionTarget})"/> only when its own setting is present.
/// </summary>
/// <remarks>
/// Each target has its own bounded queue and its own background loop, which calls <see cref="Send"/> with the events that have waited,
/// at most 100, in order. Throw to report a failure: an <see cref="HttpRequestException"/> with a
/// <see cref="HttpRequestException.StatusCode"/> is counted as <see cref="ConversionTelemetry.RejectedReason"/> and logged with the
/// status code; any other exception is counted as <see cref="ConversionTelemetry.SendFailedReason"/> and logged with its type name only,
/// never its message. A failure is counted for every event of the call. Never log a <see cref="ConversionDelivery"/>.
/// </remarks>
public interface IConversionTarget
{
    /// <summary>Gets the name that log entries and the <see cref="ConversionTelemetry.TargetTag"/> of dropped events carry. It is unique among the targets of a host, stable, and never personal data.</summary>
    string Name { get; }

    /// <summary>Gets the category the visitor must have consented to before an event is queued for the target.</summary>
    ConsentCategory Category { get; }

    /// <summary>Tells whether the target can send an event, for example because the visitor's request has the identifier the target needs.</summary>
    /// <param name="delivery">The event with the visitor's data.</param>
    /// <returns><see langword="false"/> to drop the event, counted as <see cref="ConversionTelemetry.NoIdentifierReason"/>.</returns>
    bool CanSend(ConversionDelivery delivery);

    /// <summary>Sends events, splitting them into as many requests as the target's limits need.</summary>
    /// <param name="deliveries">The events, in order.</param>
    /// <param name="ct">The token that is cancelled when the stopping host gives up sending.</param>
    /// <returns>A task that completes when the target has accepted every event.</returns>
    Task Send(IReadOnlyList<ConversionDelivery> deliveries, CancellationToken ct);
}
