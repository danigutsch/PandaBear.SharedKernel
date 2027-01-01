using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Exercises metrics commands against source and report files through their CLI entry point.</summary>
[TestScope(TestScope.Component)]
public sealed class CodeMetricsCliTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Measures_and_compares_partial_and_file_local_types(bool compare)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        var framework = FormattableString.Invariant($"net{Environment.Version.Major}.0");
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"),
            $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{framework}</TargetFramework></PropertyGroup></Project>", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "A.cs"), """
            file class Local { public class Nested { public void Run() {} } }
            public partial class Ledger { int balance; public partial void Credit(); public int Read() { int LocalRead() => GetBalance(); return LocalRead(); }
                private int GetBalance() => balance;
                public static bool IsPositive(int number) => number switch { > 0 => true, _ => false }; }
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "B.cs"), """
            file class Local { public class Nested { public void Run() {} } }
            #nullable enable
            public interface IContract { string Name { get; } }
            public class Computed { public int Current => 2; }
            public class Counter { public int Value { get; set; } }
            public class Captured(int n) { public int Read() => n; }
            public record Label(string Text);
            public static class Narrow
            {
                public static T? Value<T>(T? value) where T : class => value;
                public static T? Value<T>(T? value) where T : struct => value;
            }
            public partial class Ledger { public partial void Credit() => balance++; }
            """, ct);

        // Act
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");

        // Assert
        restore.ShouldSucceed();
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", framework, "report.json");
        measured.ShouldSucceed();
        if (compare)
        {
            var diff = await CodeMetricsProcess.RunTool(scope.Path, "compare", "report.json", "report.json", "changes.json");
            diff.ShouldSucceed();
            var changes = await File.ReadAllTextAsync(Path.Combine(scope.Path, "changes.json"), ct);
            changes.ShouldBe("[]");
        }
        else
        {
            using var report = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "report.json"), ct));
            var ledger = report.RootElement.EnumerateArray().Where(row => row.GetProperty("type").GetString() == "Ledger").ShouldHaveSingleItem();
            ledger.GetProperty("stateful").GetBoolean().ShouldBeTrue();
            var localFiles = report.RootElement.EnumerateArray().Where(row => row.GetProperty("fileLocal").GetBoolean()).ToArray();
            localFiles.All(row => !row.GetProperty("stateful").GetBoolean()).ShouldBeTrue();
            localFiles.Select(row => row.GetProperty("file").GetString()).Distinct().Order().ToArray().ShouldBe(["A.cs", "B.cs"]);
            ledger.GetProperty("methods").GetInt32().ShouldBe(2);
            ledger.GetProperty("cohesion").GetDecimal().ShouldBe(1m);
            var stateful = report.RootElement.EnumerateArray().Where(row => row.GetProperty("stateful").GetBoolean())
                .Select(row => row.GetProperty("type").GetString()).Order(StringComparer.Ordinal).ToArray();
            stateful.ShouldBe(["Captured", "Counter", "Label", "Ledger"]);
            var narrow = report.RootElement.EnumerateArray().Where(row => row.GetProperty("type").GetString() == "Narrow").ShouldHaveSingleItem();
            var signatures = narrow.GetProperty("routines").EnumerateArray().Select(row => row.GetProperty("name").GetString()).Order(StringComparer.Ordinal).ToArray();
            signatures.ShouldBe(["Narrow.Value<T>(System.Nullable<T>)", "Narrow.Value<T>(T?)"]);
        }
    }

    [Fact]
    public async Task Measures_the_other_projects_when_one_does_not_build()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        var framework = FormattableString.Invariant($"net{Environment.Version.Major}.0");
        foreach (var (name, body) in new[] { ("broken", "missing"), ("good", "n") })
        {
            var directory = Directory.CreateDirectory(Path.Combine(scope.Path, name)).FullName;
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.csproj"),
                $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{framework}</TargetFramework></PropertyGroup></Project>", ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "Sample.cs"), "public class Counter { public int Read(int n) => " + body + "; }", ct);
            var restore = await CodeMetricsProcess.Run(scope.Path, "restore", Path.Combine(name, "Sample.csproj"));
            restore.ShouldSucceed();
        }

        // Act
        var measured = await CodeMetricsProcess.RunTool(
            scope.Path, "broken/Sample.csproj", framework, "broken.json", "good/Sample.csproj", framework, "good.json");

        // Assert
        measured.ExitCode.ShouldBe(1, measured.Error);
        File.Exists(Path.Combine(scope.Path, "good.json")).ShouldBeTrue("One build measures every project, so a project that fails must not stop the others.");
        File.Exists(Path.Combine(scope.Path, "broken.json")).ShouldBeFalse();
    }

    [Fact]
    public async Task Check_preserves_policy_when_output_resolves_to_input()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        var policy = Path.Combine(scope.Path, "targets.json");
        const string contents = """{"methods":{"min":1}}""";
        await File.WriteAllTextAsync(policy, contents, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "report.json"), "[]", ct);

        // Act
        var result = await CodeMetricsProcess.RunTool(scope.Path, "check", "report.json", "./targets.json", policy);

        // Assert
        result.ExitCode.ShouldBe(2);
        var preserved = await File.ReadAllTextAsync(policy, ct);
        preserved.ShouldBe(contents);
    }
}
