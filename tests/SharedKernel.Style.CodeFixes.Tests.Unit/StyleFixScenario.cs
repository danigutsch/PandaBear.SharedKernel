extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>A test workspace together with the diagnostic that <see cref="StyleCodeFixProvider"/> is asked to fix.</summary>
internal sealed class StyleFixScenario
{
    private readonly string? _otherDocumentName;

    private StyleFixScenario(CodeFixWorkspace workspace, Diagnostic diagnostic, string? otherDocumentName)
    {
        Workspace = workspace;
        Diagnostic = diagnostic;
        _otherDocumentName = otherDocumentName;
    }

    /// <summary>Gets the workspace that holds the source under test.</summary>
    public CodeFixWorkspace Workspace { get; }

    /// <summary>Gets the diagnostic to fix.</summary>
    public Diagnostic Diagnostic { get; }

    /// <summary>Gets the provider under test.</summary>
    public StyleCodeFixProvider Provider { get; } = new();

    /// <summary>Uses a workspace that the test has prepared, with a diagnostic it has chosen.</summary>
    /// <param name="workspace">The workspace holding the source under test.</param>
    /// <param name="diagnostic">The diagnostic to fix.</param>
    public static StyleFixScenario For(CodeFixWorkspace workspace, Diagnostic diagnostic) => new(workspace, diagnostic, otherDocumentName: null);

    /// <summary>A diagnostic created at the first occurrence of the marker, without running an analyzer.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="diagnosticId">The identifier of the diagnostic.</param>
    /// <param name="marker">The text at which the diagnostic is created.</param>
    /// <param name="otherDocument">A second document of the project, or <see langword="null"/>.</param>
    public static async Task<StyleFixScenario> AtMarker(string source, string diagnosticId, string marker, (string Name, string Source)? otherDocument = null)
    {
        var workspace = CreateWorkspace(source, otherDocument);
        var diagnostic = await workspace.CreateDocumentDiagnostic(diagnosticId, marker).ConfigureAwait(false);
        return new StyleFixScenario(workspace, diagnostic, otherDocument?.Name);
    }

    /// <summary>The one diagnostic with the identifier that the style analyzer reports for the source.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="diagnosticId">The identifier of the diagnostic.</param>
    /// <exception cref="InvalidOperationException">The analyzer does not report exactly one such diagnostic.</exception>
    public static async Task<StyleFixScenario> Reported(string source, string diagnosticId) =>
        await Reported(CodeFixWorkspace.Create(source), diagnosticId).ConfigureAwait(false);

    /// <summary>The one diagnostic with the identifier that the style analyzer reports for a workspace that the test has prepared.</summary>
    /// <param name="workspace">The workspace holding the source under test.</param>
    /// <param name="diagnosticId">The identifier of the diagnostic.</param>
    /// <exception cref="InvalidOperationException">The analyzer does not report exactly one such diagnostic.</exception>
    public static async Task<StyleFixScenario> Reported(CodeFixWorkspace workspace, string diagnosticId)
    {
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer()).ConfigureAwait(false);
        return For(workspace, diagnostics.Single(candidate => candidate.Id == diagnosticId));
    }

    /// <summary>The one diagnostic of a rule that is off by default, switched on for a source with a second document.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="diagnosticId">The identifier of the rule.</param>
    /// <param name="otherDocument">The second document of the project.</param>
    /// <exception cref="InvalidOperationException">The analyzer does not report exactly one such diagnostic.</exception>
    public static async Task<StyleFixScenario> ReportedByOptInRule(string source, string diagnosticId, (string Name, string Source) otherDocument)
    {
        var workspace = CreateWorkspace(source, otherDocument);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer(), diagnosticId).ConfigureAwait(false);
        return new StyleFixScenario(workspace, diagnostics.Single(candidate => candidate.Id == diagnosticId), otherDocument.Name);
    }

    /// <summary>Returns the code actions that the provider offers for the diagnostic.</summary>
    public async Task<IReadOnlyList<CodeAction>> OfferFixes() => await Workspace.GetCodeActions(Provider, Diagnostic).ConfigureAwait(false);

    /// <summary>Applies the only offered code action.</summary>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one code action.</exception>
    public async Task<AppliedStyleFix> ApplyOnlyFix() => await ApplyFix(static _ => true).ConfigureAwait(false);

    /// <summary>Applies the only offered code action that matches.</summary>
    /// <param name="isWanted">Selects the code action.</param>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one matching code action.</exception>
    public async Task<AppliedStyleFix> ApplyFix(Func<CodeAction, bool> isWanted)
    {
        var actions = await OfferFixes().ConfigureAwait(false);
        var action = actions.Single(isWanted);
        await Workspace.ApplyCodeAction(action).ConfigureAwait(false);
        return new AppliedStyleFix(
            action.Title,
            action.EquivalenceKey,
            await Workspace.GetDocumentText().ConfigureAwait(false),
            _otherDocumentName is null ? null : await Workspace.GetDocumentText(_otherDocumentName).ConfigureAwait(false),
            await Workspace.GetCompilationDiagnostics().ConfigureAwait(false),
            Workspace.Workspace.CurrentSolution);
    }

    private static CodeFixWorkspace CreateWorkspace(string source, (string Name, string Source)? otherDocument)
    {
        var workspace = CodeFixWorkspace.Create(source);
        if (otherDocument is { } other)
        {
            _ = workspace.AddDocument(other.Source, other.Name);
        }

        return workspace;
    }
}
