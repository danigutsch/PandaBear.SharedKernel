using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>
/// Keeps the exported spans in memory. The ASP.NET Core instrumentation listens process-wide, so a tracer provider also
/// receives the spans of every other host that runs in parallel; give the exporter the server address of the test's own
/// requests to keep only those.
/// </summary>
internal sealed class RecordingActivityExporter : BaseExporter<Activity>
{
    private static readonly TimeSpan RouteTimeout = TimeSpan.FromSeconds(5);
    private readonly Lock _gate = new();
    private readonly string? _serverAddress;
    private TaskCompletionSource _nextExport = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Initializes a new instance of the <see cref="RecordingActivityExporter"/> class.</summary>
    /// <param name="serverAddress">The <c>server.address</c> of the spans to keep, or <see langword="null"/> to keep every span.</param>
    internal RecordingActivityExporter(string? serverAddress = null)
    {
        _serverAddress = serverAddress;
    }

    /// <summary>Gets the exported spans.</summary>
    internal ConcurrentQueue<Activity> Exported { get; } = new();

    /// <inheritdoc />
    public override ExportResult Export(in Batch<Activity> batch)
    {
        foreach (var activity in batch)
        {
            if (_serverAddress is null || Equals(activity.GetTagItem("server.address"), _serverAddress))
            {
                Exported.Enqueue(activity);
            }
        }

        TaskCompletionSource exported;
        lock (_gate)
        {
            exported = _nextExport;
            _nextExport = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        exported.TrySetResult();
        return ExportResult.Success;
    }

    /// <summary>Waits until a span with the given route was exported.</summary>
    /// <param name="route">The <c>http.route</c> tag.</param>
    /// <returns>The span.</returns>
    /// <exception cref="TimeoutException">No such span was exported within five seconds.</exception>
    internal async Task<Activity> WaitForRoute(string route)
    {
        var ct = TestContext.Current.CancellationToken;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RouteTimeout);
        while (true)
        {
            // Take the next export before looking, so an export between the look and the wait is not missed.
            Task nextExport;
            lock (_gate)
            {
                nextExport = _nextExport.Task;
            }

            var span = Exported.FirstOrDefault(activity => Equals(activity.GetTagItem("http.route"), route));
            if (span is not null)
            {
                return span;
            }

            try
            {
                await nextExport.WaitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"No span with the route {route} was exported.");
            }
        }
    }
}
