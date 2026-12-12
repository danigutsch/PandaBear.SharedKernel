using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.Authentication;

/// <summary>Logs and counts authentication events using only bounded values.</summary>
internal sealed partial class AuthenticationEventReporter
{
    private readonly ILogger<AuthenticationEventReporter> _logger;
    private Counter<long>? _authenticationEvents;

    /// <summary>Initializes the reporter and creates its instrument.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="meterFactory">The factory that owns and disposes the meter.</param>
    public AuthenticationEventReporter(ILogger<AuthenticationEventReporter> logger, IMeterFactory meterFactory)
    {
        _logger = logger;
        TelemetryGuard.Run(() => _authenticationEvents = CreateMeter(meterFactory).CreateCounter<long>(
            AuthenticationTelemetry.EventsCounterName,
            unit: "{event}",
            description: "JWT bearer authentication failures, challenges and forbidden results."));
    }

    /// <summary>Logs and counts an authentication event.</summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="securityEvent">The bounded event name.</param>
    /// <param name="reason">The bounded reason.</param>
    /// <param name="scheme">The authentication scheme name.</param>
    public void Report(HttpContext httpContext, string securityEvent, string reason, string scheme)
    {
        var level = IsRoutineAnonymousTraffic(securityEvent, reason) ? LogLevel.Information : LogLevel.Warning;
        TelemetryGuard.Run(() =>
        {
            var route = TelemetryHttpContext.RouteTemplate(httpContext);
            var trace = TelemetryHttpContext.TraceId(httpContext);
            LogAuthenticationEvent(_logger, level, securityEvent, reason, scheme, route, trace);
        });
        TelemetryGuard.Run(() => _authenticationEvents?.Add(
            1,
            new KeyValuePair<string, object?>(AuthenticationTelemetry.EventTag, securityEvent),
            new KeyValuePair<string, object?>(AuthenticationTelemetry.ReasonTag, reason),
            new KeyValuePair<string, object?>(AuthenticationTelemetry.SchemeTag, scheme)));
    }

    /// <summary>A challenge without a token is routine anonymous traffic; every other event is a failure worth a warning.</summary>
    private static bool IsRoutineAnonymousTraffic(string securityEvent, string reason) =>
        securityEvent == AuthenticationEventNames.Challenge && reason == AuthenticationEventNames.MissingToken;

    [LoggerMessage(
        EventId = AuthenticationTelemetry.AuthenticationEventId,
        EventName = "AuthenticationEvent",
        Message = "Authentication event {SecurityEvent} with reason {Reason} on scheme {Scheme}, route {RouteTemplate} and trace {TraceId}")]
    private static partial void LogAuthenticationEvent(ILogger logger, LogLevel level, string securityEvent, string reason, string scheme, string routeTemplate, string traceId);

    /// <summary>Creates the meter through the factory, which owns it and disposes it with the service provider.</summary>
    private static Meter CreateMeter(IMeterFactory meterFactory) => meterFactory.Create(AuthenticationTelemetry.MeterName);
}
