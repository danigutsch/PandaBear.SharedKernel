using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests SKTEST028, which reports test code that sets an environment variable outside a disposable scope.</summary>
public sealed class EnvironmentVariableAnalyzerTests
{
    private const string DiagnosticId = "SKTEST028";

    [Theory]
    [InlineData("""public sealed class Tests { [Fact] public void Reads() { Environment.SetEnvironmentVariable("TOKEN", "1"); } }""", """Environment.SetEnvironmentVariable("TOKEN", "1")""")]
    [InlineData("""public static class Capture { public static void Request() => Environment.SetEnvironmentVariable("CAPTURE", "true"); }""", """Environment.SetEnvironmentVariable("CAPTURE", "true")""")]
    [InlineData("""public sealed class Fixture { public Fixture() => System.Environment.SetEnvironmentVariable("TOKEN", null); }""", """System.Environment.SetEnvironmentVariable("TOKEN", null)""")]
    [InlineData("""public static class Capture { public static void Request() => Environment.SetEnvironmentVariable("CAPTURE", "true", EnvironmentVariableTarget.Process); }""", """Environment.SetEnvironmentVariable("CAPTURE", "true", EnvironmentVariableTarget.Process)""")]
    [InlineData("""public static class Driver { public static void Drive(Action run) { Environment.SetEnvironmentVariable("IO", "1"); try { run(); } finally { Environment.SetEnvironmentVariable("OTHER", null); } } }""", """Environment.SetEnvironmentVariable("IO", "1")""")]
    [InlineData("""public static class Capture { public static Action Request() => static () => Environment.SetEnvironmentVariable("CAPTURE", "true"); }""", """Environment.SetEnvironmentVariable("CAPTURE", "true")""")]
    public async Task Setting_a_variable_outside_a_disposable_type_is_reported(string source, string reported)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        SkipAndDelayScenario.Text(diagnostic).ShouldBe(reported);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "Set the environment variable in a disposable scope that restores it, such as EnvironmentVariableScope; this call changes it for every later test of the process");
    }

    [Theory]
    [InlineData("""public sealed class Scope : IDisposable { public Scope() => Environment.SetEnvironmentVariable("TOKEN", "1"); public void Dispose() => Environment.SetEnvironmentVariable("TOKEN", null); }""")]
    [InlineData("""public sealed class Scope : IAsyncDisposable { public void Set(string value) => Environment.SetEnvironmentVariable("TOKEN", value); public ValueTask DisposeAsync() { Environment.SetEnvironmentVariable("TOKEN", null); return default; } }""")]
    [InlineData("""public abstract class Scope : IDisposable { public abstract void Dispose(); } public sealed class Token : Scope { public Token() => Environment.SetEnvironmentVariable("TOKEN", "1"); public override void Dispose() => Environment.SetEnvironmentVariable("TOKEN", null); }""")]
    [InlineData("""public sealed class Tests : IDisposable { [Fact] public void Reads() { Environment.SetEnvironmentVariable("TOKEN", "1"); } public void Dispose() => Environment.SetEnvironmentVariable("TOKEN", null); }""")]
    [InlineData("""public static class Capture { [System.Runtime.CompilerServices.ModuleInitializer] public static void Request() => Environment.SetEnvironmentVariable("CAPTURE", "true"); }""")]
    [InlineData("""public static class Driver { public static void Drive(Action run) { var old = Environment.GetEnvironmentVariable("IO"); Environment.SetEnvironmentVariable("IO", "1"); try { run(); } finally { Environment.SetEnvironmentVariable("IO", old); } } }""")]
    [InlineData("""public static class Driver { public static async Task Drive(Func<Task> run) { Environment.SetEnvironmentVariable("IO", "1"); try { await run(); } finally { Environment.SetEnvironmentVariable("IO", null); } } }""")]
    [InlineData("""public static class Reader { public static string? Read() => Environment.GetEnvironmentVariable("TOKEN"); }""")]
    [InlineData("""public static class Own { public static void SetEnvironmentVariable(string name, string value) { } public static void Run() => SetEnvironmentVariable("TOKEN", "1"); }""")]
    public async Task A_disposable_type_and_other_calls_are_not_reported(string source)
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(DiagnosticId, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_restore_that_an_exception_skips_is_reported_with_its_set()
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(
            DiagnosticId,
            """public static class Driver { public static void Drive(Action run) { Environment.SetEnvironmentVariable("IO", "1"); run(); Environment.SetEnvironmentVariable("IO", null); } }""");

        // Assert
        diagnostics.Length.ShouldBe(2);
    }

    [Fact]
    public async Task Production_code_is_not_reported()
    {
        // Act
        var diagnostics = await SkipAndDelayScenario.Analyze(
            DiagnosticId,
            """public static class Capture { public static void Request() => Environment.SetEnvironmentVariable("CAPTURE", "true"); }""",
            referenceXunit: false);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_is_an_enabled_warning_with_a_help_link()
    {
        // Act
        var descriptor = new TestingAnalyzer().SupportedDiagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Assert
        descriptor.IsEnabledByDefault.ShouldBeTrue();
        descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        descriptor.HelpLinkUri.ShouldEndWith("README.md#sktest028", StringComparison.Ordinal);
    }
}
