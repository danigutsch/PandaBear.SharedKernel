using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Log messages of the conversions. None carries visitor data, an identifier, a token or a secret.</summary>
internal static partial class ConversionLog
{
    /// <summary>Logs that a target answered a batch of events with a status other than success.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="target">The name of the target.</param>
    /// <param name="statusCode">The status code of the answer.</param>
    [LoggerMessage(EventId = ConversionTelemetry.SendRejectedEventId, EventName = "ConversionSendRejected", Level = LogLevel.Warning, Message = "The conversion target {Target} answered with status {StatusCode}; the events are dropped.")]
    public static partial void SendRejected(ILogger logger, string target, int statusCode);

    /// <summary>Logs that sending events to a target failed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="target">The name of the target.</param>
    /// <param name="errorType">The full type name of the exception, never its message.</param>
    [LoggerMessage(EventId = ConversionTelemetry.SendFailedEventId, EventName = "ConversionSendFailed", Level = LogLevel.Warning, Message = "Sending conversion events to the target {Target} failed with {ErrorType}; the events are dropped.")]
    public static partial void SendFailed(ILogger logger, string target, string errorType);

    /// <summary>Logs how many events were not sent to a target before the shutdown timeout.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many events were dropped.</param>
    /// <param name="target">The name of the target.</param>
    [LoggerMessage(EventId = ConversionTelemetry.UnsentAtShutdownEventId, EventName = "ConversionsUnsentAtShutdown", Level = LogLevel.Warning, Message = "{Count} conversion events were not sent to the target {Target} before the shutdown timeout and are dropped.")]
    public static partial void UnsentAtShutdown(ILogger logger, int count, string target);
}
