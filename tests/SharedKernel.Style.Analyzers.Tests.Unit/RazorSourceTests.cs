using System.Collections.Immutable;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests that the style analyzers report code written in <c>.razor</c> files and no other generated code.</summary>
public sealed class RazorSourceTests
{
    private const string CurrentTime = "private static string Year() => DateTime.Now.Year.ToString();";
    private const string ElidedAwait = "private static async Task Save() { await Task.Yield(); } private static Task Submit() { return Save(); }";
    private const string Nested = "private static void Run(bool flag) { if (flag) { while (flag) { if (flag) { break; } } } }";

    [Fact]
    public async Task Style_rules_report_component_code_in_its_razor_file()
    {
        // Arrange
        var source = RazorScenario.Component(CurrentTime);

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source);

        // Assert
        var mapped = diagnostics.ShouldHaveSingleItem().Location.GetMappedLineSpan();
        mapped.Path.ShouldBe(RazorScenario.ComponentPath);
        mapped.StartLinePosition.Line.ShouldBe(11);
    }

    [Fact]
    public async Task The_awaiting_rule_reports_component_code()
    {
        // Arrange
        var source = RazorScenario.Component(ElidedAwait);

        // Act
        var diagnostics = await RazorScenario.Analyze(new RequireAsyncAnalyzer(), StyleDiagnosticIds.ElidedAwait, source);

        // Assert
        diagnostics.ShouldHaveSingleItem().Location.GetMappedLineSpan().Path.ShouldBe(RazorScenario.ComponentPath);
    }

    [Fact]
    public async Task The_complexity_rule_reports_component_code()
    {
        // Arrange
        var source = RazorScenario.Component(Nested);
        var options = ImmutableDictionary<string, string>.Empty.Add("dotnet_code_quality.SKSTYLE020.threshold", "2");

        // Act
        var diagnostics = await RazorScenario.Analyze(new CognitiveComplexityAnalyzer(), "SKSTYLE020", source, options: options);

        // Assert
        diagnostics.ShouldHaveSingleItem().Location.GetMappedLineSpan().Path.ShouldBe(RazorScenario.ComponentPath);
    }

    [Fact]
    public async Task Code_that_the_razor_compiler_adds_is_not_reported()
    {
        // Arrange
        var source = RazorScenario.Component(mapped: "private int _count;", unmapped: CurrentTime);

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Pages/About.cshtml")]
    [InlineData("grammar.y")]
    public async Task Generated_code_that_is_mapped_to_another_file_is_not_reported(string sourcePath)
    {
        // Arrange
        var source = RazorScenario.Component(CurrentTime, sourcePath: sourcePath);

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public class Report { " + CurrentTime + " }", "Report.g.cs")]
    [InlineData("[System.CodeDom.Compiler.GeneratedCode(\"tool\", \"1\")] public class Report { " + CurrentTime + " }", "Report.cs")]
    [InlineData("public class Report {\n#line hidden\n" + CurrentTime + "\n#line default\n}", "Report.cs")]
    public async Task Other_generated_code_is_not_reported(string source, string path)
    {
        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source, path);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_partial_member_that_a_generator_completes_is_not_reported()
    {
        // Arrange
        const string source = """
            internal static partial class Log
            {
                internal static partial void Started();
            }

            internal static partial class Log
            {
                [System.CodeDom.Compiler.GeneratedCode("tool", "1")]
                internal static partial void Started() { }

                internal static void Stopped() { }
            }
            """;

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.UndocumentedMember, source, "Log.cs");

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .ShouldNotContain(static message => message.Contains("Started", StringComparison.Ordinal));
        diagnostics.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("true", "Report.cs", 0)]
    [InlineData("false", "Report.g.cs", 1)]
    [InlineData("auto", "Report.cs", 1)]
    public async Task The_generated_code_option_decides_before_the_file_name(string generatedCode, string path, int expected)
    {
        // Arrange
        const string source = "public class Report { " + CurrentTime + " }";
        var options = ImmutableDictionary<string, string>.Empty.Add("generated_code", generatedCode);

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source, path, options);

        // Assert
        diagnostics.Count.ShouldBe(expected);
    }

    [Fact]
    public async Task Handwritten_code_with_a_line_directive_is_still_reported()
    {
        // Arrange
        const string source = "public class Report {\n#line 7 \"Report.template\"\n" + CurrentTime + "\n#line default\n}";

        // Act
        var diagnostics = await RazorScenario.Analyze(new StyleAnalyzer(), StyleDiagnosticIds.DirectCurrentTime, source, "Report.cs");

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }
}
