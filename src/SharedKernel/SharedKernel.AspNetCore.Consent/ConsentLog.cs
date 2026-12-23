using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Log messages of the consent package. None carries a cookie value or visitor data.</summary>
internal static partial class ConsentLog
{
    /// <summary>Logs that a response set a cookie that no declaration of the privacy catalog covers.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="cookieName">The name of the cookie, never its value.</param>
    [LoggerMessage(EventId = ConsentTelemetry.UndeclaredCookieEventId, EventName = "UndeclaredCookieSet", Level = LogLevel.Warning, Message = "A response set the cookie {CookieName}, which no privacy declaration covers.")]
    public static partial void UndeclaredCookieSet(ILogger logger, string cookieName);
}
