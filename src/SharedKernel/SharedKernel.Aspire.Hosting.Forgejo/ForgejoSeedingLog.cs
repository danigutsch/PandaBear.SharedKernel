using Microsoft.Extensions.Logging;

namespace Aspire.Hosting;

/// <summary>The lines that setting up a repository writes to its log. None carries a password, a token or an answer of the server.</summary>
internal static partial class ForgejoSeedingLog
{
    /// <summary>Logs that the repository was created.</summary>
    [LoggerMessage(EventId = 9201, EventName = "RepositoryCreated", Level = LogLevel.Information, Message = "Created {Owner}/{Repository} with {Files} files and {Issues} issues.")]
    public static partial void Created(ILogger logger, string owner, string repository, int files, int issues);

    /// <summary>Logs that the repository existed.</summary>
    [LoggerMessage(EventId = 9202, EventName = "RepositoryKept", Level = LogLevel.Information, Message = "{Owner}/{Repository} has content already, so its files and issues were not changed.")]
    public static partial void Kept(ILogger logger, string owner, string repository);

    /// <summary>Logs that a request failed.</summary>
    [LoggerMessage(EventId = 9203, EventName = "RepositorySetupRefused", Level = LogLevel.Error, Message = "Setting up the repository failed at {Request}: {Reason}.")]
    public static partial void Refused(ILogger logger, string request, string reason);

    /// <summary>Logs an unexpected error by its type, never its message.</summary>
    [LoggerMessage(EventId = 9204, EventName = "RepositorySetupFailed", Level = LogLevel.Error, Message = "Setting up the repository failed with {ErrorType}.")]
    public static partial void Failed(ILogger logger, string errorType);

    /// <summary>Logs that a webhook was set up.</summary>
    [LoggerMessage(EventId = 9205, EventName = "WebhookReady", Level = LogLevel.Information, Message = "{Owner}/{Repository} sends its events to {Receiver}.")]
    public static partial void WebhookReady(ILogger logger, string owner, string repository, string receiver);
}
