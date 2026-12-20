using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Checks target policies and their exit codes through the public command.</summary>
public sealed class CodeMetricsPolicyTests
{
    private const string Report = """
        [{"type":"Ledger","fileLocal":false,"methods":2,"cohesion":null,"routines":[{"name":"Ledger.Read()","parameters":1}]}]
        """;

    [Theory]
    [InlineData("""{"methods":{"min":2,"max":2},"parameters":{"max":1},"cohesion":{"min":1}}""", 0, 0)]
    [InlineData("""{"methods":{"max":1},"parameters":{"min":2}}""", 1, 2)]
    [InlineData("""{"parameters":{"min":0},"methods":{"max":3}}""", 0, 0)]
    public async Task Evaluates_every_applicable_bound(string policy, int status, int count)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), Report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "violations");

        // Assert
        result.ExitCode.ShouldBe(status, result.Error);
        using var violations = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "violations"), ct));
        violations.RootElement.GetArrayLength().ShouldBe(count);
        if (count > 0)
        {
            violations.RootElement[0].GetProperty("symbol").GetString().ShouldBe("Ledger");
            violations.RootElement[1].GetProperty("actual").GetInt32().ShouldBe(1);
        }
    }

    [Theory]
    [InlineData(9, 0)]
    [InlineData(8, 0)]
    [InlineData(10, 1)]
    public async Task Gates_new_and_worsening_debt_against_the_matching_symbol(int parameters, int regressions)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        const string baseline = """[{"symbol":"F","metric":"parameters","actual":9,"file":"a.cs"}]""";
        const string policy = """{"parameters":{"max":7}}""";
        var report = $$"""
            [{"type":"Local","fileLocal":true,"file":"a.cs","routines":[{"name":"F","parameters":{{parameters}},"file":"a.cs"}]},
             {"type":"Local","fileLocal":true,"file":"b.cs","routines":[{"name":"F","parameters":8,"file":"b.cs"}]}]
            """;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "baseline"), baseline, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "output", "baseline");

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        using var output = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "output"), ct));
        output.RootElement.GetArrayLength().ShouldBe(1 + regressions);
        output.RootElement.EnumerateArray().Last().GetProperty("file").GetString().ShouldBe("b.cs");
    }

    [Theory]
    [InlineData(3, true, 0)]
    [InlineData(4, false, 0)]
    [InlineData(4, true, 1)]
    public async Task Limits_cohesion_to_the_configured_population(int methods, bool stateful, int expected)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        const string policy = """{"cohesion":{"min":0.30,"minMethods":4,"statefulOnly":true}}""";
        var report = JsonSerializer.Serialize(new[] { new { type = "Ledger", fileLocal = false, cohesion = 0.25, methods, stateful } });
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "output");

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
    }

    [Theory]
    [InlineData(0.10, 0.20, 1)]
    [InlineData(0.20, 0.20, 0)]
    [InlineData(0.25, 0.20, 0)]
    [InlineData(0.30, 0.20, 0)]
    public async Task Gates_cohesion_at_the_lower_bound(double actual, double prior, int expected)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var report = JsonSerializer.Serialize(new[] { new { type = "Ledger", fileLocal = false, cohesion = actual } });
        var baseline = JsonSerializer.Serialize(new[] { new { symbol = "Ledger", metric = "cohesion", actual = prior } });
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "baseline"), baseline, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), """{"cohesion":{"min":0.30}}""", ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "output", "baseline");

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
    }

    [Theory]
    [InlineData("""[{"type":"Ledger","methods":2,"routines":[{"name":"Ledger.Read()","parameters":1,"file":"a.cs"}]}]""", false, "fileLocal")]
    [InlineData("""[{"type":"Ledger","methods":2,"routines":[{"name":"Ledger.Read()","parameters":1,"file":"a.cs"}]}]""", true, "fileLocal")]
    [InlineData("""[{"type":"Local","fileLocal":true,"methods":2,"routines":[]}]""", false, "file")]
    [InlineData("""[{"type":"Local","fileLocal":true,"methods":2,"routines":[]}]""", true, "file")]
    public async Task Rejects_a_report_that_does_not_state_where_each_type_is_scoped(string report, bool withBaseline, string missing)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), """{"methods":{"max":5},"parameters":{"max":7}}""", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "baseline"), "[]", ct);
        string[] arguments = withBaseline
            ? ["check", "report", "policy", "output", "baseline"]
            : ["check", "report", "policy", "output"];

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, arguments);

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain($"no {missing};", StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Path, "output")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("""[{"symbol":"","metric":"parameters","actual":9}]""")]
    [InlineData("""[{"symbol":"A","metric":"parameters","actual":9},{"symbol":"A","metric":"parameters","actual":10}]""")]
    [InlineData("""[{"symbol":"A","metric":"parameters"}]""")]
    public async Task Rejects_incomplete_or_duplicate_allowances(string baseline)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), Report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), """{"parameters":{"max":7}}""", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "baseline"), baseline, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "output", "baseline");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        File.Exists(Path.Combine(scope.Path, "output")).ShouldBeFalse();
    }

    [Fact]
    public async Task Directory_exclusions_apply_only_to_the_chosen_routine_metric()
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        const string report = """
            [{"type":"Database","fileLocal":false,"routines":[
                {"name":"Build","file":"Persistence/Migrations/Model.cs","sourceLines":120,"parameters":8},
                {"name":"Load","file":"Persistence/MigrationsReader/Load.cs","sourceLines":80,"parameters":1}]}]
            """;
        const string policy = """{"sourceLines":{"max":60,"excludeFilePrefixes":["Persistence/Migrations/"]},"parameters":{"max":7}}""";
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "output");

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        using var output = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "output"), ct));
        output.RootElement.EnumerateArray().Select(row => row.GetProperty("symbol").GetString()).ToArray().ShouldBe(["Load", "Build"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"typo":{"max":1}}""")]
    [InlineData("""{"methods":{}}""")]
    [InlineData("""{"methods":{"min":2,"max":1}}""")]
    [InlineData("""{"methods":{"min":2},"methods":{"max":3}}""")]
    [InlineData("""{"methods":{"min":1,"min":2}}""")]
    [InlineData("""{"methods":{"max":1,"max":2}}""")]
    [InlineData("""{"methods":{"other":1}}""")]
    [InlineData("""{"methods":{"max":"two"}}""")]
    [InlineData("""{"methods":{"min":0,"minMethods":4}}""")]
    [InlineData("""{"cohesion":{"min":0,"minMethods":-1}}""")]
    [InlineData("""{"cohesion":{"min":0,"statefulOnly":"yes"}}""")]
    [InlineData("""{"methods":{"min":1,"excludeFilePrefixes":[]}}""")]
    [InlineData("""{"sourceLines":{"max":60,"excludeFilePrefixes":[""]}}""")]
    [InlineData("""{"sourceLines":{"max":60,"excludeFilePrefixes":["dir"]}}""")]
    [InlineData("""{"sourceLines":{"max":60,"excludeFilePrefixes":["/dir/"]}}""")]
    [InlineData("""{"sourceLines":{"max":60,"excludeFilePrefixes":["../dir/"]}}""")]
    [InlineData("""{"sourceLines":{"max":60,"excludeFilePrefixes":[null]}}""")]
    [InlineData("invalid JSON")]
    public async Task Rejects_invalid_policies(string policy)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), Report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "violations");

        // Assert
        result.ExitCode.ShouldBe(2);
        File.Exists(Path.Combine(scope.Path, "violations")).ShouldBeFalse();
    }
}
