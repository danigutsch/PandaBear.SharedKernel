using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Domain.Analyzers;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Domain.CodeFixes.Tests.Unit;

/// <summary>A workspace with one reported diagnostic, ready for the domain code fix provider.</summary>
internal sealed class CodeFixScenario
{
    private readonly CodeFixWorkspace _workspace;
    private readonly Diagnostic _diagnostic;
    private readonly DomainCodeFixProvider _provider = new();

    private CodeFixScenario(CodeFixWorkspace workspace, Diagnostic diagnostic)
    {
        _workspace = workspace;
        _diagnostic = diagnostic;
    }

    /// <summary>A non-private setter is reported on the marker.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="marker">The reported text.</param>
    public static async Task<CodeFixScenario> NonPrivateSetter(string source, string marker = "set;") =>
        await Reported(source, DomainDiagnosticIds.NonPrivateSetter, marker).ConfigureAwait(false);

    /// <summary>An error class without the expected suffix is reported on the marker.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="marker">The reported text.</param>
    public static async Task<CodeFixScenario> ErrorClassSuffix(string source, string marker) =>
        await Reported(source, DomainDiagnosticIds.ErrorClassSuffix, marker).ConfigureAwait(false);

    /// <summary>Adds another document to the project.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="name">The file name of the document.</param>
    public CodeFixScenario WithDocument(string source, string name)
    {
        _ = _workspace.AddDocument(source, name);
        return this;
    }

    /// <summary>Returns the code actions the provider offers for the diagnostic.</summary>
    public async Task<IReadOnlyList<CodeAction>> GetCodeActions() =>
        await _workspace.GetCodeActions(_provider, _diagnostic).ConfigureAwait(false);

    /// <summary>Applies the only offered fix.</summary>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix.</exception>
    public async Task<AppliedFix> ApplyOnlyFix()
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        var action = actions.Single();
        await _workspace.ApplyCodeAction(action).ConfigureAwait(false);
        return await AppliedFix.Read(_workspace, action).ConfigureAwait(false);
    }

    private static async Task<CodeFixScenario> Reported(string source, string diagnosticId, string marker)
    {
        var workspace = CodeFixWorkspace.Create(source);
        return new CodeFixScenario(workspace, await workspace.CreateDocumentDiagnostic(diagnosticId, marker).ConfigureAwait(false));
    }
}
