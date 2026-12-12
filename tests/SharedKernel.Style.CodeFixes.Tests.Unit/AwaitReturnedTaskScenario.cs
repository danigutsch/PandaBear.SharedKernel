extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using RequireAsyncAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.RequireAsyncAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces for SKSTYLE021 code fix tests and applies the fix.</summary>
internal static class AwaitReturnedTaskScenario
{
    /// <summary>Sets the project-wide severity of CA2007.</summary>
    /// <param name="workspace">The workspace to change.</param>
    /// <param name="severity">The severity CA2007 gets.</param>
    public static void SetSeverity(CodeFixWorkspace workspace, ReportDiagnostic severity)
    {
        var options = workspace.Project.CompilationOptions.ShouldNotBeNull();
        var solution = workspace.Project
            .WithCompilationOptions(options.WithSpecificDiagnosticOptions(options.SpecificDiagnosticOptions.SetItem("CA2007", severity)))
            .Solution;
        workspace.Workspace.TryApplyChanges(solution).ShouldBeTrue();
    }

    /// <summary>Adds an analyzer configuration file to the project: a global one when the text starts with <c>is_global</c>, otherwise <c>/.editorconfig</c>.</summary>
    /// <param name="workspace">The workspace to change.</param>
    /// <param name="text">The content of the file.</param>
    public static void AddAnalyzerConfig(CodeFixWorkspace workspace, string text)
    {
        var solution = workspace.Workspace.CurrentSolution.AddAnalyzerConfigDocument(
            DocumentId.CreateNewId(workspace.Project.Id),
            ".editorconfig",
            SourceText.From(text),
            filePath: text.StartsWith("is_global", StringComparison.Ordinal) ? "/.globalconfig" : "/.editorconfig");
        workspace.Workspace.TryApplyChanges(solution).ShouldBeTrue();
    }

    /// <summary>Creates a workspace whose class holds the member beside task-returning helpers.</summary>
    /// <param name="member">The member declaration under test.</param>
    public static CodeFixWorkspace Create(string member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return CodeFixWorkspace.Create($$"""
        public interface IContract { Task<int> Load(); }
        public partial class C{{(member.Contains("IContract.", StringComparison.Ordinal) ? " : IContract" : "")}}
        {
            private static async Task<int> Inner() { await Task.Yield(); return 1; }
            private static async Task<int> Other(int first = 0, int second = 0) { await Task.Yield(); return first + second; }
            private static async ValueTask<int> InnerValue() { await Task.Yield(); return 1; }
            private static async ValueTask RunValue() => await Task.Yield();
            private static async Task Run() => await Task.Yield();
            private static async Task<bool> Check() { await Task.Yield(); return true; }
            private static async ValueTask<bool> CheckValue() { await Task.Yield(); return true; }
            {{(member.Contains("partial", StringComparison.Ordinal) ? "public partial Task<int> Part();" : "")}}
            {{member}}
        }
        """, new CodeFixWorkspaceOptions { NullableContextOptions = NullableContextOptions.Enable });
    }

    /// <summary>Applies the single SKSTYLE021 fix, checks that the result compiles without warnings, and returns the document text.</summary>
    /// <param name="member">The member declaration under test.</param>
    /// <param name="configure">Changes the workspace before the analyzer runs, or null.</param>
    /// <param name="marker">Text at which to create the diagnostic instead of running the analyzer, for expression lambdas that are reported only on request, or null.</param>
    public static async Task<string> Fix(string member, Action<CodeFixWorkspace>? configure = null, string? marker = null)
    {
        var workspace = Create(member);
        configure?.Invoke(workspace);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new RequireAsyncAnalyzer());
        var diagnostic = marker is not null
            ? await workspace.CreateDocumentDiagnostic("SKSTYLE021", marker)
            : diagnostics.Count == 1 ? diagnostics[0] : diagnostics.ShouldHaveSingleItem(static candidate => Text(candidate) == "Local");
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var compilerDiagnostics = await workspace.GetCompilationDiagnostics();
        compilerDiagnostics.Where(static candidate => candidate.Severity >= DiagnosticSeverity.Warning).ShouldBeEmpty();
        var remaining = await workspace.GetAnalyzerDiagnostics(new RequireAsyncAnalyzer());
        remaining.Where(candidate => candidate.Location.SourceSpan.Start == diagnostic.Location.SourceSpan.Start).ShouldBeEmpty();
        return await workspace.GetDocumentText();
    }

    private static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);
}
