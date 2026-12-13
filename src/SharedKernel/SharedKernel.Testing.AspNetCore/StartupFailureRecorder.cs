using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.Testing.AspNetCore;

/// <summary>Keeps the exception a Generic Host logs when it fails to start, which it does before it disposes itself.</summary>
internal sealed class StartupFailureRecorder : ILoggerProvider, ILogger
{
    private const string HostCategory = "Microsoft.Extensions.Hosting.Internal.Host";
    private const string StartupFaulted = "HostedServiceStartupFaulted";

    private volatile Exception? _failure;

    /// <summary>Gets the logged startup failure, or <see langword="null"/> when the host logged none.</summary>
    public Exception? Failure => _failure;

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) =>
        string.Equals(categoryName, HostCategory, StringComparison.Ordinal) ? this : NullLogger.Instance;

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (string.Equals(eventId.Name, StartupFaulted, StringComparison.Ordinal))
        {
            _failure = exception;
        }
    }

    /// <summary>Releases no resources.</summary>
    public void Dispose()
    {
    }
}
