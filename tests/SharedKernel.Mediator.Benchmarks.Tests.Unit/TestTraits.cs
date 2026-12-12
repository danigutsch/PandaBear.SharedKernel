namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>Trait values that tag the benchmark tests by component and capability.</summary>
internal static class TestTraits
{
    /// <summary>Component trait value that identifies the SharedKernel.Mediator.Benchmarks assembly.</summary>
    public const string BenchmarksComponent = "SharedKernel.Mediator.Benchmarks";

    /// <summary>Capability trait value for the analyzer regression gate decisions.</summary>
    public const string RegressionGateCapability = "AnalyzerRegressionGate";

    /// <summary>Capability trait value for the analyzer workloads.</summary>
    public const string WorkloadCapability = "AnalyzerWorkloads";
}
