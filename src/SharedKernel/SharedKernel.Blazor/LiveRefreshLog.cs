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

    /// <summary>Logs that the script of the island could not be loaded, so that the island refreshes the page without it.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure, attached to the record.</param>
    /// <param name="errorType">The full type name of the exception.</param>
    [LoggerMessage(EventId = 7003, EventName = "LiveRefreshScriptUnavailable", Level = LogLevel.Warning, Message = "The live refresh script could not be loaded, so a refresh can overtake a form post of the page. Error type: {ErrorType}.")]
    public static partial void ScriptUnavailable(ILogger logger, Exception exception, string errorType);
}
