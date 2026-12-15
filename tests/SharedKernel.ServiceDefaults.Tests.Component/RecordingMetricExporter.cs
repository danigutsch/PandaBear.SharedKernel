using System.Collections.Concurrent;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Keeps the names and tag keys of every exported metric in memory.</summary>
/// <param name="metricNames">Receives each exported metric name.</param>
/// <param name="tagKeys">Receives each exported tag key, when a test cares for them.</param>
internal sealed class RecordingMetricExporter(ConcurrentQueue<string> metricNames, ConcurrentQueue<string>? tagKeys = null) : BaseExporter<Metric>
{
    /// <inheritdoc />
    public override ExportResult Export(in Batch<Metric> batch)
    {
        foreach (var metric in batch)
        {
            metricNames.Enqueue(metric.Name);
            if (tagKeys is null)
            {
                continue;
            }

            foreach (ref readonly var point in metric.GetMetricPoints())
            {
                foreach (var tag in point.Tags)
                {
                    tagKeys.Enqueue(tag.Key);
                }
            }
        }

        return ExportResult.Success;
    }
}
