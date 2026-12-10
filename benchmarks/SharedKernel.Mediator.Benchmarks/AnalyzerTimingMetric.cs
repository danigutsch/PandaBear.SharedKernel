using System.Text.Json.Serialization;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>The paired compiler-overhead ratio that the analyzer regression gate compares with its baseline.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AnalyzerTimingMetric>))]
internal enum AnalyzerTimingMetric
{
    /// <summary>The median paired ratio of wall-clock times, which any other process on the machine can inflate.</summary>
    PairedElapsedRatio,

    /// <summary>The median paired ratio of process CPU times, which excludes time the process spent descheduled.</summary>
    PairedCpuRatio,
}
