using Microsoft.Extensions.Logging;

namespace SharedKernel.Blazor;

/// <summary>Log messages of <see cref="LiveRefresh"/>. None carries a topic, an address or data of the page.</summary>
internal static partial class LiveRefreshLog
{
    /// <summary>Logs that a refresh of the page failed for a reason other than a circuit that is gone.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure, attached to the record.</param>
    /// <param name="errorType">The full type name of the exception.</param>
    [LoggerMessage(EventId = 7002, EventName = "LiveRefreshFailed", Level = LogLevel.Error, Message = "A live refresh of the page failed. Error type: {ErrorType}.")]
    public static partial void RefreshFailed(ILogger logger, Exception exception, string errorType);
}
