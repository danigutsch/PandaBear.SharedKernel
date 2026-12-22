using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Runs a document-wide Fix All of <see cref="StyleCodeFixProvider"/>.</summary>
internal static class DocumentFixAll
{
    /// <summary>Applies the Fix All of the only code action offered for the first diagnostic to the main document.</summary>
    /// <param name="workspace">The workspace to change.</param>
    /// <param name="diagnosticId">The identifier of the diagnostics.</param>
    /// <param name="diagnostics">The diagnostics of the main document.</param>
    /// <exception cref="InvalidOperationException">Not exactly one code action is offered, or there is no Fix All action.</exception>
    public static async Task Apply(CodeFixWorkspace workspace, string diagnosticId, IReadOnlyList<Diagnostic> diagnostics)
    {
        var provider = new StyleCodeFixProvider();
        var actions = await workspace.GetCodeActions(provider, diagnostics[0]).ConfigureAwait(false);
        var context = new FixAllContext(workspace.Document, provider, FixAllScope.Document,
            actions.Single().EquivalenceKey, [diagnosticId], new ResultProjectionFixAllDiagnostics(diagnostics),
            TestContext.Current.CancellationToken);
        var fix = await provider.GetFixAllProvider().GetFixAsync(context).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The provider offers no Fix All action.");
        await workspace.ApplyCodeAction(fix).ConfigureAwait(false);
    }
}
