using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Exercises the multi-project gate through the installed command's entry point.</summary>
public sealed class CodeMetricsScanTests
{
    [Fact]
    public async Task Scan_checks_each_project_with_its_own_optional_allowance()
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var framework = FormattableString.Invariant($"net{Environment.Version.Major}.0");
        var projects = new[] { "one/Sample.csproj", "two/Sample.csproj" };
        foreach (var project in projects)
        {
            var directory = Directory.CreateDirectory(Path.Combine(scope.Path, Path.GetDirectoryName(project)!)).FullName;
            await File.WriteAllTextAsync(Path.Combine(scope.Path, project),
                $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{framework}</TargetFramework></PropertyGroup></Project>", ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.cs"), "public class Counter { public int Read(int n) => n; }", ct);
            var restore = await CodeMetricsProcess.Run(scope.Path, "restore", project);
            restore.ExitCode.ShouldBe(0, restore.Error);
        }
        await File.WriteAllLinesAsync(Path.Combine(scope.Path, "projects"),
            [Path.Combine("..", Path.GetFileName(scope.Path), projects[0]), projects[1]], ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "targets"), """{"parameters":{"max":0}}""", ct);

        // Act
        var first = await CodeMetricsProcess.RunTool(scope.Path, "scan", "projects", "targets", "baselines", "results");

        // Assert
        first.ExitCode.ShouldBe(1, first.Error);
        foreach (var project in projects)
        {
            var evidence = Path.Combine(scope.Path, "results", project, framework, "violations.json");
            var directory = Directory.CreateDirectory(Path.Combine(scope.Path, "baselines", project)).FullName;
            File.Copy(evidence, Path.Combine(directory, framework + ".json"));
        }

        var ratcheted = await CodeMetricsProcess.RunTool(scope.Path, "scan", "projects", "targets", "baselines", "results");
        ratcheted.ExitCode.ShouldBe(0, ratcheted.Error);
        var result = Path.Combine(scope.Path, "results", projects[1], framework, "violations.json");
        using var rows = JsonDocument.Parse(await File.ReadAllBytesAsync(result, ct));
        rows.RootElement.GetArrayLength().ShouldBe(0);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[".."]""")]
    [InlineData("""[""]""")]
    [InlineData("""["dir/framework"]""")]
    [InlineData("""["net1.0"]""")]
    public async Task Scan_fails_if_a_framework_cannot_be_measured(string frameworks)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Path.Combine(scope.Path, "obj"));
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "obj", "project.assets.json"),
            "{\"project\":{\"restore\":{\"originalTargetFrameworks\":" + frameworks + "}}}", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "projects"), "missing.csproj", ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "scan", "projects", "targets", "baselines", "results");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
    }

    [Theory]
    [InlineData("results/baselines", "projects", "targets")]
    [InlineData(".", "projects", "targets")]
    [InlineData("baselines", "results/projects", "targets")]
    [InlineData("baselines", "projects", "results/targets")]
    public async Task Scan_keeps_inputs_outside_results(string baselines, string inventory, string targets)
    {
        // Arrange
        using var scope = new TemporaryDirectory();

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "scan", inventory, targets, baselines, "results");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Error.ShouldContain("separate input and output", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../outside.csproj")]
    [InlineData("missing.csproj")]
    [InlineData("not-a-project.txt")]
    public async Task Scan_rejects_an_invalid_project_inventory(string project)
    {
        // Arrange
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "projects"), project, TestContext.Current.CancellationToken);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "scan", "projects", "targets", "baselines", "results");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
    }
}
