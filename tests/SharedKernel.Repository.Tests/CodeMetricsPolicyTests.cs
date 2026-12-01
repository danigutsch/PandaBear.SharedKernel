using System.Text.Json;

namespace SharedKernel.Repository.Tests;

/// <summary>Checks target policies and their exit codes through the public command.</summary>
public sealed class CodeMetricsPolicyTests
{
    private const string Report = """
        [{"type":"Ledger","methods":2,"cohesion":null,"routines":[{"name":"Ledger.Read()","parameters":1}]}]
        """;

    [Theory]
    [InlineData("""{"methods":{"min":2,"max":2},"parameters":{"max":1},"cohesion":{"min":1}}""", 0, 0)]
    [InlineData("""{"methods":{"max":1},"parameters":{"min":2}}""", 1, 2)]
    [InlineData("""{"parameters":{"min":0},"methods":{"max":3}}""", 0, 0)]
    public async Task Evaluates_every_applicable_bound(string policy, int status, int count)
    {
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), Report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "violations");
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
    [InlineData("{}")]
    [InlineData("""{"typo":{"max":1}}""")]
    [InlineData("""{"methods":{}}""")]
    [InlineData("""{"methods":{"min":2,"max":1}}""")]
    [InlineData("""{"methods":{"min":2},"methods":{"max":3}}""")]
    [InlineData("""{"methods":{"min":1,"min":2}}""")]
    [InlineData("""{"methods":{"max":1,"max":2}}""")]
    [InlineData("""{"methods":{"other":1}}""")]
    [InlineData("""{"methods":{"max":"two"}}""")]
    [InlineData("invalid JSON")]
    public async Task Rejects_invalid_policies(string policy)
    {
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report"), Report, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "policy"), policy, ct);
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report", "policy", "violations");
        result.ExitCode.ShouldBe(2);
        File.Exists(Path.Combine(scope.Path, "violations")).ShouldBeFalse();
    }
}
