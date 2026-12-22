extern alias testingcodefixes;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>A workspace with one reported diagnostic, ready for the testing code fix provider.</summary>
internal sealed class TestingCodeFixScenario
{
    private readonly CodeFixWorkspace _workspace;

    private TestingCodeFixScenario(CodeFixWorkspace workspace, Diagnostic diagnostic)
    {
        _workspace = workspace;
        Diagnostic = diagnostic;
    }

    /// <summary>Gets the reported diagnostic.</summary>
    public Diagnostic Diagnostic { get; }

    /// <summary>Gets the code fix provider under test.</summary>
    public CodeFixProvider Provider { get; } = new testingcodefixes::SharedKernel.Testing.CodeFixes.TestingCodeFixProvider();

    /// <summary>The diagnostic is reported on the marker of a document with the default usings.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="diagnosticId">The reported identifier.</param>
    /// <param name="marker">The reported text.</param>
    /// <param name="properties">The properties of the diagnostic.</param>
    public static async Task<TestingCodeFixScenario> Reported(
        string source,
        string diagnosticId,
        string marker,
        ImmutableDictionary<string, string?>? properties = null) =>
        await Reported(CodeFixTestWorkspace.Create(source), diagnosticId, marker, properties).ConfigureAwait(false);

    /// <summary>The diagnostic is reported on the marker of a specially configured workspace.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="diagnosticId">The reported identifier.</param>
    /// <param name="marker">The reported text.</param>
    /// <param name="properties">The properties of the diagnostic.</param>
    public static async Task<TestingCodeFixScenario> Reported(
        CodeFixWorkspace workspace,
        string diagnosticId,
        string marker,
        ImmutableDictionary<string, string?>? properties = null) =>
        new(workspace, await workspace.CreateDocumentDiagnostic(diagnosticId, marker, properties).ConfigureAwait(false));

    /// <summary>SKTEST017 is reported on an assertion without a user message overload, in a file without the default usings.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="marker">The reported text.</param>
    /// <param name="documentationMode">How XML documentation comments are parsed.</param>
    public static async Task<TestingCodeFixScenario> UserMessageOverload(
        string source,
        string marker,
        DocumentationMode documentationMode = DocumentationMode.Parse) =>
        await Reported(
            CodeFixTestWorkspace.Create(source, includeDefaultUsings: false, documentationMode: documentationMode),
            TestingDiagnosticIds.AssertionUserMessageOverload,
            marker).ConfigureAwait(false);

    /// <summary>The analyzer itself reports exactly one diagnostic with the identifier.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="diagnosticId">The reported identifier.</param>
    public static async Task<TestingCodeFixScenario> AnalyzerReported(string source, string diagnosticId)
    {
        var workspace = CodeFixTestWorkspace.Create(source);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new TestingAnalyzer()).ConfigureAwait(false);
        return new TestingCodeFixScenario(workspace, diagnostics.Single(diagnostic => diagnostic.Id == diagnosticId));
    }

    /// <summary>The analyzer itself reports an assertion wrapper diagnostic on exactly the assertion.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="assertion">The reported assertion.</param>
    public static async Task<TestingCodeFixScenario> AssertionWrapper(string source, string assertion)
    {
        var workspace = CodeFixTestWorkspace.Create(source);
        var text = await workspace.GetDocumentText().ConfigureAwait(false);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new TestingAnalyzer()).ConfigureAwait(false);
        return new TestingCodeFixScenario(workspace, diagnostics
            .Where(static diagnostic => diagnostic.Id == TestingDiagnosticIds.XunitAssertionWrapper)
            .Single(diagnostic => string.Equals(
                text.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length),
                assertion,
                StringComparison.Ordinal)));
    }

    /// <summary>Returns the code actions the provider offers for the diagnostic.</summary>
    public async Task<IReadOnlyList<CodeAction>> GetCodeActions() =>
        await _workspace.GetCodeActions(Provider, Diagnostic).ConfigureAwait(false);

    /// <summary>Applies the only offered fix.</summary>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix.</exception>
    public async Task<AppliedTestingFix> ApplyOnlyFix()
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        return await Apply(actions.Single(), actions.Count).ConfigureAwait(false);
    }

    /// <summary>Applies the offered fix with the given title.</summary>
    /// <param name="title">The exact title of the fix.</param>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix with that title.</exception>
    public async Task<AppliedTestingFix> ApplyFix(string title)
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        return await Apply(actions.Single(action => string.Equals(action.Title, title, StringComparison.Ordinal)), actions.Count).ConfigureAwait(false);
    }

    private async Task<AppliedTestingFix> Apply(CodeAction action, int offeredCount)
    {
        await _workspace.ApplyCodeAction(action).ConfigureAwait(false);
        var updatedText = await _workspace.GetDocumentText().ConfigureAwait(false);
        return new AppliedTestingFix(_workspace, action, offeredCount, updatedText);
    }
}
