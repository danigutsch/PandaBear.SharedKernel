using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Host whose privacy setup is chosen by the test and whose log records reach a capturing exporter, disposed together.</summary>
internal sealed class PrivacyLogHost : IDisposable
{
    private readonly IHost host;

    /// <summary>Builds the host without default log providers, applies <paramref name="configurePrivacy"/>, and adds the capturing exporter after it.</summary>
    /// <param name="configurePrivacy">Applies the observability and privacy registrations the test is about.</param>
    public PrivacyLogHost(Action<HostApplicationBuilder> configurePrivacy)
    {
        ArgumentNullException.ThrowIfNull(configurePrivacy);
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        configurePrivacy(builder);
        builder.Logging.AddOpenTelemetry(logging =>
            logging.AddProcessor(_ => new SimpleLogRecordExportProcessor(new PrivacyLogExporter(Records))));
        host = builder.Build();
        Logger = host.Services.GetRequiredService<ILogger<PrivacyLogHost>>();
    }

    /// <summary>Gets the log records that reached the exporter after privacy processing.</summary>
    public ConcurrentQueue<CapturedPrivacyLogRecord> Records { get; } = new();

    /// <summary>Gets a logger resolved from the host.</summary>
    public ILogger Logger { get; }

    /// <summary>Writes an error whose state is an empty list of values, so the record has no attributes.</summary>
    /// <param name="exception">The exception of the record.</param>
    public void LogWithoutAttributes(Exception exception)
    {
#pragma warning disable SKSTYLE007 // Only a state that is an empty list of values gives a record without attributes.
        Logger.Log(LogLevel.Error, new EventId(1), Array.Empty<KeyValuePair<string, object?>>(), exception, static (_, _) => "private");
#pragma warning restore SKSTYLE007
    }

    /// <summary>Disposes the underlying host.</summary>
    public void Dispose() => host.Dispose();
}
