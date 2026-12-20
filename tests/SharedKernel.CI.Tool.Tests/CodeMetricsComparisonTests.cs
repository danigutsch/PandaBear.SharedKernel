using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Verifies routine matching between two metric reports.</summary>
public sealed class CodeMetricsComparisonTests
{
    [Fact]
    public async Task Compares_added_removed_changed_and_relocated_file_local_routines()
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        const string baseline = """
            [{"fileLocal":false,"routines":[{"name":"M","file":"a.cs","line":2,"cognitiveComplexity":1,"branchComplexity":2}]},
            {"fileLocal":true,"routines":[
            {"name":"F","file":"a.cs","line":3,"cognitiveComplexity":0,"branchComplexity":1},
            {"name":"F","file":"b.cs","line":4,"cognitiveComplexity":0,"branchComplexity":1}]}]
            """;
        const string current = """
            [{"fileLocal":false,"routines":[{"name":"M","file":"other.cs","line":6,"cognitiveComplexity":1,"branchComplexity":3}]},
            {"fileLocal":true,"routines":[
            {"name":"F","file":"b.cs","line":4,"cognitiveComplexity":0,"branchComplexity":1},
            {"name":"F","file":"c.cs","line":5,"cognitiveComplexity":0,"branchComplexity":1}]}]
            """;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "base"), baseline, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "head"), current, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "compare", "base", "head", "diff");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        using var delta = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "diff"), ct));
        var changes = delta.RootElement;
        changes.GetArrayLength().ShouldBe(3);
        changes[0].GetProperty("status").GetString().ShouldBe("removed");
        changes[0].GetProperty("file").GetString().ShouldBe("a.cs");
        changes[1].GetProperty("status").GetString().ShouldBe("added");
        changes[1].GetProperty("file").GetString().ShouldBe("c.cs");
        changes[2].GetProperty("status").GetString().ShouldBe("changed");
        changes[2].GetProperty("branchDelta").GetInt32().ShouldBe(1);
    }

    [Theory]
    [InlineData("""[{"routines":[{"name":"M","file":"a.cs","line":2,"cognitiveComplexity":1,"branchComplexity":2}]}]""", "fileLocal")]
    [InlineData("""
        [{"fileLocal":false,"routines":[
        {"name":"M","file":"a.cs","line":2,"cognitiveComplexity":1,"branchComplexity":2},
        {"name":"M","file":"a.cs","line":3,"cognitiveComplexity":0,"branchComplexity":1}]}]
        """, "repeats")]
    public async Task Comparing_a_report_that_is_not_a_measurement_of_this_tool_fails(string report, string reason)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "compare", "report", "report", "changes");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Path, "changes")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, "--help")]
    [InlineData(0, "-h")]
    [InlineData(2, "unknown")]
    [InlineData(2, "project", "framework", "./project")]
    [InlineData(1, "missing.csproj", "unused", "output")]
    [InlineData(2, "compare", "base", "head", "./head")]
    [InlineData(0, "validate-paths", "proj", "", "", "report", "", "")]
    [InlineData(0, "validate-paths", "proj", "base", "policy", "report", "changes", "violations")]
    [InlineData(2, "validate-paths", "proj", "base", "policy", "report", "changes", "./changes")]
    public async Task Handles_help_usage_and_preflight(int expected, params string[] arguments)
    {
        // Arrange
        using var scope = new TemporaryDirectory();

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, arguments);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
    }
}
