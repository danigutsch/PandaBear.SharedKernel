using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Specifies how the metrics command counts the constants that suppressions and exemptions name.</summary>
public sealed class CodeMetricsSuppressionTests
{
    private static readonly string Framework = FormattableString.Invariant($"net{Environment.Version.Major}.0");

    [Theory]
    [InlineData("[System.Diagnostics.CodeAnalysis.SuppressMessage(Categories.Design, Rules.CA1031, Justification = Reasons.Logged)]", 1)]
    [InlineData("[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(Categories.Design, Rules.CA1031, Justification = Reasons.Logged)]", 1)]
    [InlineData("[SharedKernel.CodeAnalysis.RuleExemption(Rules.CA1031, Reasons.Logged)]", 1)]
    [InlineData("[System.ComponentModel.Description(Reasons.Logged)]", 2)]
    public async Task Coupling_leaves_out_the_constants_that_only_explain_a_suppression(string attribute, int coupling)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"),
            $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{Framework}</TargetFramework></PropertyGroup></Project>", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Worker.cs"), $$"""
            public class Worker
            {
                {{attribute}}
                public void Run() { }
            }
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Constants.cs"), """
            public static class Categories { public const string Design = "Design"; }
            public static class Rules { public const string CA1031 = "CA1031"; }
            public static class Reasons { public const string Logged = "The host logs it."; }
            namespace SharedKernel.CodeAnalysis
            {
                public sealed class RuleExemptionAttribute : System.Attribute { public RuleExemptionAttribute(string ruleId, string reason) { } }
            }
            """, ct);
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");
        restore.ExitCode.ShouldBe(0, restore.Error);

        // Act
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", Framework, "report.json");

        // Assert
        measured.ExitCode.ShouldBe(0, measured.Error);
        using var report = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "report.json"), ct));
        var worker = report.RootElement.EnumerateArray().ShouldHaveSingleItem(static row => row.GetProperty("type").GetString() == "Worker");
        worker.GetProperty("coupling").GetInt32().ShouldBe(coupling);
    }
}
