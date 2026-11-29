using System.Text.Json;

namespace SharedKernel.Repository.Tests;

/// <summary>Guards the per-file detail of <c>coverage verify --details</c> and <c>--details-output</c>.</summary>
public sealed class CoverageDetailsTests
{
    private const string DetailsPath = "TestResults/coverage-details.json";

    [Fact]
    public async Task Details_list_uncovered_lines_and_conditions_of_merged_reports_by_uncovered_count()
    {
        // Arrange: src/Core.cs is hit and branched differently by two reports; src/Alpha.cs sorts first but misses less.
        using var scope = new CoverageTestScope(0);
        File.Delete(Path.Combine(scope.Root, "coverage.xml"));
        scope.WriteFile("src/Alpha.cs", "a\nb\nc\n");
        scope.Patch += "--- /dev/null\n+++ b/src/Alpha.cs\n@@ -0,0 +1,3 @@\n+a\n+b\n+c\n";
        scope.WriteFile("results/A/coverage.cobertura.xml", CoverageTestScope.Report(
            "src/Core.cs", [(1, true, "25% (1/4)"), (2, false, null), (3, false, null), (4, false, null), (5, false, null)]));
        scope.WriteFile("results/A/alpha.cobertura.xml", CoverageTestScope.Report("src/Alpha.cs", [(1, false, null), (2, false, null), (3, true, null)]));
        scope.WriteFile("results/B/coverage.cobertura.xml", CoverageTestScope.Report(
            "src/Core.cs", [(1, false, "50% (2/4)"), (2, true, null), (3, false, "0% (0/2)"), (4, false, null), (5, false, null)]));

        // Act
        var result = await scope.RecordAndVerifyWithOptions(["--details", "--details-output", DetailsPath], "results");

        // Assert: the gate still fails, and the detail explains every uncovered line and condition.
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(
            "Uncovered changed code by file, most uncovered first:\n"
            + "src/Core.cs: 7 uncovered of 11 (2/5 lines, 2/6 conditions)\n"
            + "  uncovered lines: 3, 4, 5\n"
            + "  partial conditions: line 1 2/4, line 3 0/2\n"
            + "src/Alpha.cs: 2 uncovered of 3 (1/3 lines, 0/0 conditions)\n"
            + "  uncovered lines: 1, 2\n"
            + "Coverage: 5/14 changed executable lines and conditions; required 80%.\n",
            StringComparison.Ordinal);
        using var details = JsonDocument.Parse(scope.ReadFile(DetailsPath));
        var root = details.RootElement;
        root.GetProperty("counted").GetBoolean().ShouldBeTrue();
        root.GetProperty("covered").GetInt64().ShouldBe(5);
        root.GetProperty("total").GetInt64().ShouldBe(14);
        var files = root.GetProperty("files").EnumerateArray().ToArray();
        files.Select(static file => file.GetProperty("path").GetString()).ShouldBe(["src/Core.cs", "src/Alpha.cs"]);
        var core = files[0];
        core.GetProperty("covered").GetInt64().ShouldBe(4);
        core.GetProperty("total").GetInt64().ShouldBe(11);
        core.GetProperty("uncovered").GetInt64().ShouldBe(7);
        core.GetProperty("hitLines").GetInt64().ShouldBe(2);
        core.GetProperty("lines").GetInt64().ShouldBe(5);
        core.GetProperty("hitConditions").GetInt64().ShouldBe(2);
        core.GetProperty("conditions").GetInt64().ShouldBe(6);
        core.GetProperty("uncoveredLines").EnumerateArray().Select(static line => line.GetInt32()).ShouldBe([3, 4, 5]);
        core.GetProperty("partialConditions").EnumerateArray()
            .Select(static condition => (condition.GetProperty("line").GetInt32(), condition.GetProperty("covered").GetInt32(), condition.GetProperty("total").GetInt32()))
            .ShouldBe([(1, 2, 4), (3, 0, 2)]);
        files[1].GetProperty("partialConditions").GetArrayLength().ShouldBe(0);
        using var gate = JsonDocument.Parse(scope.ReadFile("TestResults/coverage-gate.json"));
        files.Sum(static file => file.GetProperty("covered").GetInt64()).ShouldBe(gate.RootElement.GetProperty("covered").GetInt64());
        files.Sum(static file => file.GetProperty("total").GetInt64()).ShouldBe(gate.RootElement.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task Details_leave_out_excluded_files_that_the_gate_does_not_count()
    {
        // Arrange
        using var scope = new CoverageTestScope(3);
        scope.WriteFile("src/Generated.g.cs", "generated\n");
        scope.Patch += "--- /dev/null\n+++ b/src/Generated.g.cs\n@@ -0,0 +1 @@\n+generated\n";
        scope.WriteFile("generated.xml", CoverageTestScope.Report("src/Generated.g.cs", [(1, false, null)]));

        // Act
        var result = await scope.RecordAndVerifyWithOptions(["--details", "--details-output", DetailsPath], "coverage.xml", "generated.xml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("src/Core.cs: 2 uncovered of 5 (3/5 lines, 0/0 conditions)\n  uncovered lines: 4, 5\n", StringComparison.Ordinal);
        result.Output.ShouldNotContain("Generated", StringComparison.Ordinal);
        using var details = JsonDocument.Parse(scope.ReadFile(DetailsPath));
        details.RootElement.GetProperty("files").EnumerateArray().Select(static file => file.GetProperty("path").GetString()).ShouldBe(["src/Core.cs"]);
        details.RootElement.GetProperty("covered").GetInt64().ShouldBe(3);
        details.RootElement.GetProperty("total").GetInt64().ShouldBe(5);
    }

    [Fact]
    public async Task Details_of_a_change_without_counted_code_are_empty_and_the_gate_passes()
    {
        // Arrange
        using var scope = new CoverageTestScope(0) { Patch = string.Empty };

        // Act
        var result = await scope.RecordAndVerifyWithOptions(["--details", "--details-output", DetailsPath]);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("No changed executable lines or conditions.\nCoverage: 0/0 ", StringComparison.Ordinal);
        using var details = JsonDocument.Parse(scope.ReadFile(DetailsPath));
        details.RootElement.GetProperty("covered").GetInt64().ShouldBe(0);
        details.RootElement.GetProperty("total").GetInt64().ShouldBe(0);
        details.RootElement.GetProperty("files").GetArrayLength().ShouldBe(0);
        details.RootElement.TryGetProperty("error", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Details_output_is_written_with_the_error_when_the_check_cannot_count()
    {
        // Arrange
        using var scope = new CoverageTestScope(5);
        File.Delete(Path.Combine(scope.Root, "coverage.xml"));

        // Act
        var result = await scope.RecordAndVerifyWithOptions(["--details-output", DetailsPath]);

        // Assert
        result.ExitCode.ShouldBe(2);
        using var details = JsonDocument.Parse(scope.ReadFile(DetailsPath));
        details.RootElement.GetProperty("counted").GetBoolean().ShouldBeFalse();
        details.RootElement.GetProperty("files").GetArrayLength().ShouldBe(0);
        details.RootElement.GetProperty("error").GetString().ShouldNotBeNull().ShouldContain("coverage.xml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_options_the_gate_prints_only_its_totals_and_writes_no_details()
    {
        // Arrange
        using var scope = new CoverageTestScope(4);

        // Act
        var result = await scope.RecordAndVerify();

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldNotContain("uncovered", StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Root, DetailsPath)).ShouldBeFalse();
    }
}
