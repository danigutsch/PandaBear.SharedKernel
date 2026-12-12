namespace SharedKernel.AspNetCore.Authentication;

/// <summary>
/// Names the meter, counter, tags and log event identifier of the opt-in JWT bearer events, so a host can subscribe, alert and filter
/// without copying string literals. No measurement or log entry carries a token, a claim or exception text.
/// </summary>
public static class AuthenticationTelemetry
{
    /// <summary>The name of the meter, registered by <c>AddInstrumentation</c> through its <c>SharedKernel.*</c> pattern.</summary>
    public const string MeterName = "SharedKernel.AspNetCore.Authentication";

    /// <summary>The counter of JWT bearer authentication failures, challenges and forbidden results, tagged with <see cref="EventTag"/>, <see cref="ReasonTag"/> and <see cref="SchemeTag"/>.</summary>
    public const string EventsCounterName = "sharedkernel.aspnetcore.authentication.events";

    /// <summary>The tag that carries the authentication event: <c>authentication_failed</c>, <c>challenge</c> or <c>forbidden</c>.</summary>
    public const string EventTag = "sharedkernel.aspnetcore.authentication.event";

    /// <summary>The tag that carries a bounded authentication reason such as <c>token_expired</c>; never token, claim or exception text.</summary>
    public const string ReasonTag = "sharedkernel.aspnetcore.authentication.reason";

    /// <summary>The tag that carries the authentication scheme name.</summary>
    public const string SchemeTag = "sharedkernel.aspnetcore.authentication.scheme";

    /// <summary>The stable log event identifier of an authentication event.</summary>
    public const int AuthenticationEventId = 4501;
}
