using Microsoft.Extensions.Logging;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>Log messages of the change listener. None carries a payload, a channel name, a connection string or an exception message.</summary>
internal static partial class ChangeListenerLog
{
    /// <summary>Logs that the listener is connected, listens on its channels and published a catch-up.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="channelCount">The number of channels listened on.</param>
    [LoggerMessage(EventId = 3201, EventName = "ChangeListenerConnected", Level = LogLevel.Information, Message = "The change listener is connected and listens on {ChannelCount} channels.")]
    public static partial void Connected(ILogger logger, int channelCount);

    /// <summary>Logs that the listener could not connect or lost its connection, and when it tries again.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="errorType">The full type name of the exception.</param>
    /// <param name="sqlState">The SQLSTATE that PostgreSQL reported, or <c>none</c>.</param>
    /// <param name="attempt">The number of failures since the last successful connect.</param>
    /// <param name="retryDelay">The delay before the next attempt.</param>
    [LoggerMessage(EventId = 3202, EventName = "ChangeListenerDisconnected", Level = LogLevel.Warning, Message = "The change listener has no connection and tries again in {RetryDelay}. Error type: {ErrorType}. SQLSTATE: {SqlState}. Attempt: {Attempt}.")]
    public static partial void Disconnected(ILogger logger, string errorType, string sqlState, int attempt, TimeSpan retryDelay);
}
