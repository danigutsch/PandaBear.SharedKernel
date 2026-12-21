using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Testing;

namespace SharedKernel.Mediator.Benchmarks.Tests.Unit;

/// <summary>
/// Tests that the regression workloads measure what they claim: every shipped analyzer has one, each compiles and makes its
/// analyzer report, and the committed baseline holds exactly the suites that the gate measures.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.WorkloadCapability)]
public sealed class AnalyzerRegressionWorkloadsTests
{
    [Fact]
    public void Every_shipped_diagnostic_analyzer_has_exactly_one_workload()
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        var shipped = Directory.GetDirectories(Path.Combine(root, "src", "SharedKernel"), "*.Analyzers")
            .Select(Path.GetFileName)
            .SelectMany(static name => Assembly.Load(new AssemblyName(name!)).GetTypes())
            .Where(static type => type is { IsAbstract: false, IsPublic: true }
                && type.IsSubclassOf(typeof(DiagnosticAnalyzer))
                && type.GetCustomAttribute<DiagnosticAnalyzerAttribute>() is not null)
            .Select(static type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Act
        var measured = AnalyzerRegressionWorkloads.Create(WorkloadRuns.SmallCount)
            .Select(static workload => workload.Analyzer.GetType().FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        shipped.ShouldNotBeEmpty();
        measured.ShouldBe(shipped);
    }

    [Theory]
    [MemberData(nameof(WorkloadRuns.Analyzers), MemberType = typeof(WorkloadRuns))]
    public async Task Workload_compiles_without_errors_and_its_analyzer_reports_more_as_the_workload_grows(string analyzer)
    {
        // Arrange
        var small = WorkloadRuns.Workload(WorkloadRuns.SmallCount, analyzer);
        var larger = WorkloadRuns.Workload(WorkloadRuns.LargerCount, analyzer);

        // Act
        var smallRun = await WorkloadRuns.Run(small);
        var largerRun = await WorkloadRuns.Run(larger);

        // Assert
        smallRun.ShouldHaveRunItsAnalyzer();
        largerRun.ShouldHaveRunItsAnalyzer();
        var smallDiagnostics = smallRun.Diagnostics;
        var largerDiagnostics = largerRun.Diagnostics;
        small.CreateCompilation().GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ShouldBeEmpty();
        var supported = small.Analyzer.SupportedDiagnostics.Select(static descriptor => descriptor.Id).ToHashSet(StringComparer.Ordinal);
        smallDiagnostics.ShouldNotBeEmpty();
        smallDiagnostics.ShouldAllSatisfy(diagnostic => supported.Contains(diagnostic.Id).ShouldBeTrue(diagnostic.Id));
        largerDiagnostics.Length.ShouldBeGreaterThan(smallDiagnostics.Length);
    }

    [Fact]
    public async Task Committed_baseline_holds_each_measured_suite_once_with_the_measured_settings()
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        var path = Path.Combine(root, "benchmarks", "SharedKernel.Mediator.Benchmarks", "analyzer-baseline.json");
        var baseline = JsonSerializer.Deserialize<AnalyzerRegressionBaseline>(
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ShouldNotBeNull();

        // Act
        var measured = AnalyzerRegressionCommand.Suites().Select(static suite => suite.Suite).ToArray();

        // Assert
        baseline.Measurements.Select(static item => item.Suite).ShouldBeEquivalentTo(measured);
        baseline.Measurements.Length.ShouldBe(measured.Length);
        baseline.GateMetric.ShouldBe(AnalyzerRegressionGate.TimingMetric);
        baseline.MaximumCompilerOverheadRatio.ShouldBe(AnalyzerRegressionGate.MaximumCompilerOverheadRatio);
        baseline.MaximumAllocationRatio.ShouldBe(AnalyzerRegressionGate.MaximumAllocationRatio);
        baseline.ComparisonPairs.ShouldBe(PairedCompilerMeasurement.PairCount);
        baseline.Samples.ShouldBe(AnalyzerSuiteMeasurement.Samples);
        baseline.Iterations.ShouldBe(AnalyzerSuiteMeasurement.Iterations);
    }
}
