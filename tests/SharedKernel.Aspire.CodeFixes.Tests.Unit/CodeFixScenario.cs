using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Aspire.Analyzers;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Aspire.CodeFixes.Tests.Unit;

/// <summary>A workspace with one reported diagnostic, ready for the Aspire code fix provider.</summary>
internal sealed class CodeFixScenario
{
    private readonly CodeFixWorkspace _workspace;
    private readonly Diagnostic _diagnostic;
    private readonly AspireCodeFixProvider _provider = new();

    private CodeFixScenario(CodeFixWorkspace workspace, Diagnostic diagnostic)
    {
        _workspace = workspace;
        _diagnostic = diagnostic;
    }

    /// <summary>An image pin that lacks or malforms the tag or digest is reported on the marker.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="marker">The reported text.</param>
    public static async Task<CodeFixScenario> ImageTagAndDigest(string source, string marker)
    {
        var workspace = CodeFixWorkspace.Create(source);
        return new CodeFixScenario(
            workspace,
            await workspace.CreateDocumentDiagnostic(AspireDiagnosticIds.ImageTagAndDigest, marker).ConfigureAwait(false));
    }

    /// <summary>Returns the code actions the provider offers for the diagnostic.</summary>
    public async Task<IReadOnlyList<CodeAction>> GetCodeActions() =>
        await _workspace.GetCodeActions(_provider, _diagnostic).ConfigureAwait(false);

    /// <summary>Applies the only offered fix and returns the updated main document.</summary>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix.</exception>
    public async Task<AppliedFix> ApplyOnlyFix()
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        await _workspace.ApplyCodeAction(actions.Single()).ConfigureAwait(false);
        return new AppliedFix(await _workspace.GetDocumentText().ConfigureAwait(false));
    }
}
