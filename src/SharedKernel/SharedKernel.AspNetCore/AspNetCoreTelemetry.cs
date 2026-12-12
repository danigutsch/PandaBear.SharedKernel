namespace SharedKernel.AspNetCore;

/// <summary>
/// Names the meter, instrument, tags and log event identifier that the opt-in unhandled-exception handler emits, so consumers can
/// subscribe, alert and filter without copying string literals. The Authentication and RateLimiting packages name their own telemetry.
/// </summary>
public static class AspNetCoreTelemetry
{
    /// <summary>The name of the meter that owns every instrument in this package.</summary>
    public const string MeterName = "SharedKernel.AspNetCore";

    /// <summary>The counter of unhandled exceptions, tagged with <see cref="ErrorTypeTag" />, <see cref="RouteTemplateTag" /> and <see cref="HandledTag" />.</summary>
    public const string UnhandledExceptionsCounterName = "sharedkernel.aspnetcore.unhandled_exceptions";

    /// <summary>The semantic-convention tag that carries the full type name of the exception.</summary>
    public const string ErrorTypeTag = "error.type";

    /// <summary>The semantic-convention tag <c>http.route</c> that carries the matched route template, or <see cref="UnmatchedRoute" />.</summary>
    public const string RouteTemplateTag = "http.route";

    /// <summary>The boolean tag that states whether a handler produced a response for the exception.</summary>
    public const string HandledTag = "sharedkernel.aspnetcore.handled";

    /// <summary>The route template reported when no endpoint matched the request.</summary>
    public const string UnmatchedRoute = "unmatched";

    /// <summary>The stable log event identifier of an unhandled exception.</summary>
    public const int UnhandledExceptionEventId = 4001;
}
