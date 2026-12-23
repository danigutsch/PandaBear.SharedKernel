namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Names the meter, counter, tags, tag values and log event identifiers of the conversions, so a host can alert on lost conversions
/// without copying string literals. No measurement or log entry carries visitor data.
/// </summary>
public static class ConversionTelemetry
{
    /// <summary>The name of the meter, registered by <c>AddInstrumentation</c> through its <c>SharedKernel.*</c> pattern.</summary>
    public const string MeterName = "SharedKernel.AspNetCore.Conversions";

    /// <summary>The counter of conversion events that were not delivered to a target, tagged with <see cref="TargetTag"/> and <see cref="ReasonTag"/>.</summary>
    public const string DroppedEventsCounterName = "sharedkernel.conversions.events.dropped";

    /// <summary>The tag that carries the <see cref="IConversionTarget.Name"/> of the target that did not receive the event.</summary>
    public const string TargetTag = "sharedkernel.conversions.target";

    /// <summary>The tag that carries why an event was dropped.</summary>
    public const string ReasonTag = "sharedkernel.conversions.reason";

    /// <summary>The visitor did not consent to the category of the target, so nothing was queued or sent for it.</summary>
    public const string NoConsentReason = "no_consent";

    /// <summary>The visitor's request carried none of the identifiers the target needs, such as the <c>_ga</c> cookie.</summary>
    public const string NoIdentifierReason = "no_identifier";

    /// <summary>The event is older than <see cref="ConversionEvent.MaximumAge"/>, which the targets no longer accept or join to browser data.</summary>
    public const string ExpiredReason = "expired";

    /// <summary>The target's queue was full, because the target is slow or unreachable or the site is busier than the queue allows.</summary>
    public const string QueueFullReason = "queue_full";

    /// <summary>The target answered with a status other than success.</summary>
    public const string RejectedReason = "rejected";

    /// <summary>Sending to the target failed or timed out.</summary>
    public const string SendFailedReason = "send_failed";

    /// <summary>The host was stopping: the event came after the stop began, or was still queued or in flight when the shutdown timeout ended.</summary>
    public const string ShutdownReason = "shutdown";

    /// <summary>The log event identifier of a target's answer other than success; the entry carries the target name and the status code only.</summary>
    public const int SendRejectedEventId = 4801;

    /// <summary>The log event identifier of a send to a target that failed; the entry carries the target name and the exception type name only.</summary>
    public const int SendFailedEventId = 4802;

    /// <summary>The log event identifier of the events that were not sent before the shutdown timeout; the entry carries their count and the target name.</summary>
    public const int UnsentAtShutdownEventId = 4803;
}
