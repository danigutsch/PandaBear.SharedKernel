using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for SKSTYLE037, which reports production code that decides on the text of an exception message.</summary>
public sealed class ExceptionMessageMatchAnalyzerTests
{
    private const string DiagnosticId = "SKSTYLE037";

    [Theory]
    [InlineData("""public bool Run(Exception e) => e.Message.Contains("missing", StringComparison.Ordinal);""", """e.Message.Contains("missing", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(InvalidOperationException e) => e.Message.StartsWith("No ", StringComparison.Ordinal);""", """e.Message.StartsWith("No ", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(Exception e) => e.Message.EndsWith("gone.", StringComparison.Ordinal);""", """e.Message.EndsWith("gone.", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(Exception e) => e.Message.Equals("gone", StringComparison.Ordinal);""", """e.Message.Equals("gone", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(Exception e) => e.Message.IndexOf("gone", StringComparison.Ordinal) >= 0;""", """e.Message.IndexOf("gone", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(Exception e) => string.Equals(e.Message, "gone", StringComparison.Ordinal);""", """string.Equals(e.Message, "gone", StringComparison.Ordinal)""")]
    [InlineData("""public bool Run(Exception e) => e.Message == "gone";""", "e.Message == \"gone\"")]
    [InlineData("""public bool Run(Exception e) => "gone" != e.Message;""", "\"gone\" != e.Message")]
    [InlineData("""public bool Run(Exception e) => e.Message is "gone" or "lost";""", "e.Message is \"gone\" or \"lost\"")]
    [InlineData("""public bool Run(Exception e) => e.InnerException?.Message.Contains("gone", StringComparison.Ordinal) == true;""", """.Message.Contains("gone", StringComparison.Ordinal)""")]
    [InlineData("""public void Run() { try { } catch (System.IO.IOException e) when (e.Message.Contains("Read-only", StringComparison.OrdinalIgnoreCase)) { throw; } }""", """e.Message.Contains("Read-only", StringComparison.OrdinalIgnoreCase)""")]
    public async Task A_decision_on_the_text_of_an_exception_message_is_reported(string member, string text)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        DelayScenario.Text(diagnostic).ShouldBe(text);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(
            "The text of an exception message changes with the runtime version and the language; decide on the exception type or its data instead");
    }

    [Theory]
    [InlineData("public string Run(Exception e) => e.Message;")]
    [InlineData("public int Run(Exception e) => e.Message.Length;")]
    [InlineData("public string Run(Exception e) => e.Message.Trim();")]
    [InlineData("public bool Run(Exception e) => e.HResult == 5;")]
    [InlineData("public bool Run(Exception e) => e.Message == null;")]
    [InlineData("public bool Run(Exception e) => e.Message is { Length: > 0 };")]
    [InlineData("public bool Run(Exception e) => string.IsNullOrEmpty(e.Message);")]
    [InlineData("""public bool Run(Exception e) => e.ToString().Contains("gone", StringComparison.Ordinal);""")]
    [InlineData("""public bool Run(Own own) => own.Message.Contains("own", StringComparison.Ordinal) || own.Message == "own";""")]
    [InlineData("""public string Run(Exception e) => "Failed: " + e.Message;""")]
    public async Task Reading_a_message_without_deciding_on_its_text_is_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.Source(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public bool Run(Exception e) => e.Message == Moved;")]
    [InlineData("public bool Run(Exception e) => string.Equals(e.Message, Moved, StringComparison.Ordinal);")]
    [InlineData("public bool Run(Exception e) => e.Message.Equals(Texts.Gone, StringComparison.Ordinal);")]
    [InlineData("public bool Run(Exception e) => e.Message is Moved;")]
    [InlineData("public bool Run(Exception e) => e.Message.Equals((object)Moved);")]
    public async Task Equality_with_a_constant_that_names_a_message_of_the_same_assembly_is_not_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.MessageSource(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("public bool Run(Exception e) => e.Message.StartsWith(Moved, StringComparison.Ordinal);")]
    [InlineData("public bool Run(Exception e) => e.Message.Contains(Texts.Gone, StringComparison.Ordinal);")]
    [InlineData("public bool Run(Exception e) { const string local = \"gone\"; return e.Message == local; }")]
    [InlineData("public bool Run(Exception e) => e.Message == string.Empty;")]
    [InlineData("public bool Run(Exception e, string expected) => e.Message == expected;")]
    public async Task A_part_of_a_message_or_a_value_that_names_no_message_is_reported(string member)
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(ProductionRuleScenario.MessageSource(member), [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_exception_type_of_the_same_assembly_is_reported()
    {
        // Arrange
        const string source = """
            public sealed class QuotaException(string message) : Exception(message);

            public static class Quota
            {
                public static bool IsDaily(QuotaException e) => e.Message.StartsWith("Daily", StringComparison.Ordinal);
            }
            """;

        // Act
        var diagnostics = await DelayScenario.Analyze(source, [], diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Generated_code_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(
            ProductionRuleScenario.Source("""public bool Run(Exception e) => e.Message == "gone";"""), [], "Worker.g.cs", DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_compilation_that_references_xUnit_is_test_code_and_is_not_reported()
    {
        // Act
        var diagnostics = await DelayScenario.Analyze(
            ProductionRuleScenario.Source("""public bool Run(Exception e) => e.Message == "gone";"""),
            [typeof(FactAttribute).Assembly],
            diagnosticId: DiagnosticId);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_is_an_enabled_warning_with_a_help_link()
    {
        // Act
        var descriptor = new StyleAnalyzer().SupportedDiagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Assert
        descriptor.IsEnabledByDefault.ShouldBeTrue();
        descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        descriptor.HelpLinkUri.ShouldEndWith("README.md#skstyle037", StringComparison.Ordinal);
    }
}
