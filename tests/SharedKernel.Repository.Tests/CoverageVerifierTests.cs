namespace SharedKernel.Repository.Tests;

/// <summary>Verifies the coverage verifier's shorter entry points, which compare against <c>HEAD</c> and report no details.</summary>
public sealed class CoverageVerifierTests
{
    private const string GateEvidence = CoverageVerifier.DefaultGateEvidencePath;
    private const string SymbolEvidence = CoverageVerifier.DefaultSymbolEvidencePath;

    [Fact]
    public async Task Verify_without_details_writes_the_result_and_the_gate_evidence()
    {
        // Arrange
        using var scope = new CoverageTestScope(5);
        var verifier = new CoverageVerifier(scope.Processes.Machine());
        using var output = new InvariantStringWriter();
        await verifier.RecordSymbols(scope.Root, SymbolEvidence, TextWriter.Null, TestContext.Current.CancellationToken);

        // Act
        await verifier.Verify(
            scope.Root, ["coverage.xml"], CoverageTestScope.BaseRevision, SymbolEvidence, GateEvidence, output, TestContext.Current.CancellationToken);

        // Assert
        output.ToString().ShouldContain("Coverage: 5/5 changed executable lines and conditions; required 80%.", StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Root, GateEvidence)).ShouldBeTrue();
    }

    [Fact]
    public async Task Verify_without_details_fails_below_the_threshold()
    {
        // Arrange
        using var scope = new CoverageTestScope(3);
        var verifier = new CoverageVerifier(scope.Processes.Machine());
        await verifier.RecordSymbols(scope.Root, SymbolEvidence, TextWriter.Null, TestContext.Current.CancellationToken);
        Func<Task> verify = async () => await verifier.Verify(
            scope.Root, ["coverage.xml"], CoverageTestScope.BaseRevision, SymbolEvidence, GateEvidence, TextWriter.Null, TestContext.Current.CancellationToken);

        // Act
        var failure = await verify.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("Changed-code coverage 3/5 is below the required 80%.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Staged_measurement_without_a_base_compares_the_index_with_the_head_commit()
    {
        // Arrange
        using var scope = new CoverageTestScope(4);
        var processes = new ProcessLog((_, arguments, _) => Task.FromResult(arguments.Contains("--cached") ? scope.Patch! : string.Empty));
        var verifier = new CoverageVerifier(processes.Machine());
        using var output = new InvariantStringWriter();

        // Act
        await verifier.MeasureStaged(scope.Root, ["coverage.xml"], output, TestContext.Current.CancellationToken);

        // Assert
        output.ToString().ShouldContain("src/Core.cs 4/5 executable lines, 0/0 conditions.", StringComparison.Ordinal);
        output.ToString().ShouldContain("Staged coverage measured 4/5 changed executable lines and conditions.", StringComparison.Ordinal);
        processes.Commands.ShouldContain(static command => command.EndsWith(" --cached HEAD --", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Staged_measurement_with_evidence_and_no_base_compares_the_head_commit_with_the_captured_tree()
    {
        // Arrange
        using var scenario = new StagedCoverageEvidenceScenario();
        var capture = await scenario.Capture("TestResults/current", 1, 2, 3);
        capture.ExitCode.ShouldBe(0, capture.Error);
        var verifier = new CoverageVerifier(scenario.Processes.Machine());
        using var output = new InvariantStringWriter();

        // Act
        await verifier.MeasureStagedWithEvidence(
            scenario.Root, ["TestResults/current/execution-library/results/coverage-evidence.json"], output, TestContext.Current.CancellationToken);

        // Assert
        output.ToString().ShouldContain("Staged coverage measured 3/3 changed executable lines and conditions.", StringComparison.Ordinal);
        scenario.Processes.Commands.ShouldContain(static command => command.EndsWith(
            " HEAD " + StagedCoverageEvidenceScenario.CurrentTree + " --", StringComparison.Ordinal));
    }
}
