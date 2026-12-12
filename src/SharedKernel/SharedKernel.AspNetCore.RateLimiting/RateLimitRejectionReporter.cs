using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>Logs and counts rate-limit rejections using only bounded values.</summary>
internal sealed partial class RateLimitRejectionReporter
{
    private readonly ILogger<RateLimitRejectionReporter> _logger;
    private Counter<long>? _rateLimitRejections;

    /// <summary>Initializes the reporter and creates its instrument.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="meterFactory">The factory that owns and disposes the meter.</param>
    public RateLimitRejectionReporter(ILogger<RateLimitRejectionReporter> logger, IMeterFactory meterFactory)
    {
        _logger = logger;
        TelemetryGuard.Run(() => _rateLimitRejections = CreateMeter(meterFactory).CreateCounter<long>(
            RateLimitingTelemetry.RejectionsCounterName,
            unit: "{request}",
            description: "Requests rejected by a rate-limit policy."));
    }

    /// <summary>Logs and counts a rate-limit rejection.</summary>
    /// <param name="httpContext">The rejected request.</param>
    /// <param name="policy">The application-owned policy name.</param>
    public void Report(HttpContext httpContext, string policy)
    {
        TelemetryGuard.Run(() =>
        {
            var route = TelemetryHttpContext.RouteTemplate(httpContext);
            var trace = TelemetryHttpContext.TraceId(httpContext);
            LogRateLimitRejection(_logger, policy, httpContext.Response.StatusCode, route, trace);
        });
        TelemetryGuard.Run(() => _rateLimitRejections?.Add(1, new KeyValuePair<string, object?>(RateLimitingTelemetry.PolicyTag, policy)));
    }

    [LoggerMessage(
        EventId = RateLimitingTelemetry.RejectionEventId,
        EventName = "RateLimitRejection",
        Level = LogLevel.Warning,
        Message = "Rate limit policy {Policy} rejected a request with status {StatusCode} on route {RouteTemplate} and trace {TraceId}")]
    private static partial void LogRateLimitRejection(ILogger logger, string policy, int statusCode, string routeTemplate, string traceId);

    /// <summary>Creates the meter through the factory, which owns it and disposes it with the service provider.</summary>
    private static Meter CreateMeter(IMeterFactory meterFactory) => meterFactory.Create(RateLimitingTelemetry.MeterName);
}
