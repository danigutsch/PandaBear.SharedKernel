extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Runs the style analyzer and applies the SKSTYLE026 code fixes for <see cref="UnrestoredPragmaCodeFixTests"/>.</summary>
internal static class UnrestoredPragmaScenario
{
    private const string DiagnosticId = "SKSTYLE026";

    /// <summary>Loads the style analyzer into the project, so a code fix can read the category of its diagnostics.</summary>
    /// <param name="workspace">The workspace to change.</param>
    public static void AddAnalyzer(CodeFixWorkspace workspace)
    {
        var solution = workspace.Project.AddAnalyzerReference(new AnalyzerImageReference([new StyleAnalyzer()])).Solution;
        workspace.Workspace.TryApplyChanges(solution).ShouldBeTrue();
    }

    /// <summary>Applies the SKSTYLE026 fix whose title starts with <paramref name="title"/>, checks that the result compiles and is no longer reported, and returns the text.</summary>
    /// <param name="workspace">The workspace to change.</param>
    /// <param name="title">The start of the code action title.</param>
    public static async Task<string> Apply(CodeFixWorkspace workspace, string title)
    {
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        var diagnostic = diagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem(action => action.Title.StartsWith(title, StringComparison.Ordinal)));
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var errors = compilationDiagnostics.Where(static item => item.Severity == DiagnosticSeverity.Error);
        errors.ShouldBeEmpty();
        var remaining = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        remaining.ShouldNotContain(static item => item.Id == DiagnosticId);
        return await workspace.GetDocumentText();
    }
}
