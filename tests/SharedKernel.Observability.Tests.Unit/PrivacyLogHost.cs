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

    /// <summary>Disposes the underlying host.</summary>
    public void Dispose() => host.Dispose();
}
