extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE033 code fix, which replaces a literal category or rule with its constant.</summary>
public sealed class SuppressionConstantCodeFixTests
{
    private const string DiagnosticId = "SKSTYLE033";

    [Fact]
    public async Task Fix_replaces_the_literal_and_imports_the_constants()
    {
        // Arrange
        var workspace = SuppressionConstantScenario.Create("""
            using System.Diagnostics.CodeAnalysis;

            public static class Cleanup
            {
                [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The host logs it.")]
                public static void Run() { }
            }
            """);
        var diagnostics = await SuppressionConstantScenario.Diagnostics(workspace);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostics[1]);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem(static action => action.Title == "Use RuleIds.CA1031"));

        // Assert
        var changed = await workspace.GetDocumentText();
        changed.ShouldContain("""[SuppressMessage("Design", RuleIds.CA1031, Justification = "The host logs it.")]""", StringComparison.Ordinal);
        changed.ShouldContain("using SharedKernel.CodeAnalysis;", StringComparison.Ordinal);
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var errors = compilationDiagnostics.Where(static item => item.Severity == DiagnosticSeverity.Error);
        errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Fix_all_replaces_every_literal_and_imports_the_constants_once()
    {
        // Arrange
        var workspace = SuppressionConstantScenario.Create("""
            using System.Diagnostics.CodeAnalysis;

            public static class Cleanup
            {
                [SuppressMessage("Design", "CA1031", Justification = "The host logs it.")]
                public static void First() { }

                [SuppressMessage(
                    "Usage",
                    "CA2213:Disposable fields should be disposed",
                    Justification = "The window disposes it.")]
                public static void Second() { }
            }
            """);
        var provider = new StyleCodeFixProvider();
        var diagnostics = await SuppressionConstantScenario.Diagnostics(workspace);
        var actions = await workspace.GetCodeActions(provider, diagnostics[0]);

        // Act
        var context = new FixAllContext(workspace.Document, provider, FixAllScope.Document,
            actions.ShouldHaveSingleItem().EquivalenceKey, [DiagnosticId], new ResultProjectionFixAllDiagnostics(diagnostics),
            TestContext.Current.CancellationToken);
        var fix = await provider.GetFixAllProvider().GetFixAsync(context);
        await workspace.ApplyCodeAction(fix.ShouldNotBeNull());

        // Assert
        var changed = await workspace.GetDocumentText();
        changed.ShouldContain("""[SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The host logs it.")]""", StringComparison.Ordinal);
        changed.ShouldContain("""
                [SuppressMessage(
                    RuleCategories.Usage,
                    RuleIds.CA2213,
                    Justification = "The window disposes it.")]
            """, StringComparison.Ordinal);
        changed.Split("using SharedKernel.CodeAnalysis;").Length.ShouldBe(2);
        var remaining = await SuppressionConstantScenario.Diagnostics(workspace);
        remaining.ShouldBeEmpty();
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var errors = compilationDiagnostics.Where(static item => item.Severity == DiagnosticSeverity.Error);
        errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("using System.Diagnostics.CodeAnalysis;\nusing Xunit;\n", "using System.Diagnostics.CodeAnalysis;\nusing SharedKernel.CodeAnalysis;\nusing Xunit;\n", "RuleIds.CA1031")]
    [InlineData("using System.Diagnostics.CodeAnalysis;\r\n", "using System.Diagnostics.CodeAnalysis;\r\nusing SharedKernel.CodeAnalysis;\r\n", "RuleIds.CA1031")]
    [InlineData("using Zebra = System.String;\n", "using SharedKernel.CodeAnalysis;\n\nusing Zebra = System.String;\n", "RuleIds.CA1031")]
    [InlineData("using SharedKernel.CodeAnalysis;\n", "using SharedKernel.CodeAnalysis;\n", "RuleIds.CA1031")]
    [InlineData("using RuleIds = System.String;\n", "using RuleIds = System.String;\n", "SharedKernel.CodeAnalysis.RuleIds.CA1031")]
    public async Task Fix_keeps_the_directives_sorted_and_the_name_unambiguous(string directives, string expectedDirectives, string expectedRule)
    {
        // Arrange
        const string declaration = """
            namespace Xunit { }
            [System.Diagnostics.CodeAnalysis.SuppressMessage(SharedKernel.CodeAnalysis.RuleCategories.Design, "CA1031", Justification = "The host logs it.")]
            public static class Cleanup;
            """;
        var workspace = SuppressionConstantScenario.Create(directives + declaration, defaultUsings: string.Empty);
        var diagnostics = await SuppressionConstantScenario.Diagnostics(workspace);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostics.ShouldHaveSingleItem());
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());

        // Assert
        var changed = await workspace.GetDocumentText();
        changed.ShouldBe(expectedDirectives + declaration.Replace("\"CA1031\"", expectedRule, StringComparison.Ordinal));
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var errors = compilationDiagnostics.Where(static item => item.Severity == DiagnosticSeverity.Error);
        errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""[SuppressMessage("API Design", SharedKernel.CodeAnalysis.RuleIds.CA1031, Justification = "The host logs it.")]""", true)]
    [InlineData("""[SuppressMessage("Design", "CA1031", Justification = "The host logs it.")]""", false)]
    public async Task No_fix_is_offered_without_a_matching_constant(string attribute, bool declareConstants)
    {
        // Arrange
        var workspace = SuppressionConstantScenario.Create($$"""
            using System.Diagnostics.CodeAnalysis;

            public static class Cleanup
            {
                {{attribute}}
                public static void Run() { }
            }
            """, declareConstants);
        var diagnostics = await SuppressionConstantScenario.Diagnostics(workspace);
        diagnostics.ShouldNotBeEmpty();

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostics[0]);

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pragma_becomes_a_suppression_with_constants_when_the_project_has_them()
    {
        // Arrange
        var workspace = SuppressionConstantScenario.Create("""
            public sealed class Plugin
            {
                public Task<int> Load()
                {
                    #pragma warning disable SKSTYLE014 // The audit stamp records the wall clock of the host.
                    return Task.FromResult(1);
                }
            }
            """);
        UnrestoredPragmaScenario.AddAnalyzer(workspace);

        // Act
        var changed = await UnrestoredPragmaScenario.Apply(workspace, "Replace the pragma with [SuppressMessage] on the member");

        // Assert
        changed.ShouldContain(
            """[System.Diagnostics.CodeAnalysis.SuppressMessage(SharedKernel.CodeAnalysis.RuleCategories.Style, SharedKernel.CodeAnalysis.RuleIds.SKSTYLE014, Justification = "The audit stamp records the wall clock of the host.")]""",
            StringComparison.Ordinal);
        var remaining = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        remaining.ShouldNotContain(static item => item.Id == DiagnosticId);
    }
}
