using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals;

/// <summary>Log messages of the change signals. None carries a channel, a key or data of a subscriber.</summary>
internal static partial class ChangeSignalLog
{
    /// <summary>Logs that a handler threw while it handled a signal.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure, attached to the record.</param>
    /// <param name="errorType">The full type name of the exception.</param>
    [LoggerMessage(EventId = 3101, EventName = "ChangeSignalHandlerFailed", Level = LogLevel.Error, Message = "A change signal handler failed. Error type: {ErrorType}.")]
    public static partial void HandlerFailed(ILogger logger, Exception exception, string errorType);
}
