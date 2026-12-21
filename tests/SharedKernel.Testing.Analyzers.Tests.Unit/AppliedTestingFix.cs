using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>The fix that was applied and the state of the workspace after it.</summary>
internal sealed class AppliedTestingFix(CodeFixWorkspace workspace, CodeAction action, int offeredCount, string updatedText)
{
    /// <summary>Gets the workspace the fix was applied to.</summary>
    public CodeFixWorkspace Workspace { get; } = workspace;

    /// <summary>Gets the title of the applied fix.</summary>
    public string Title { get; } = action.Title;

    /// <summary>Gets the equivalence key of the applied fix.</summary>
    public string? EquivalenceKey { get; } = action.EquivalenceKey;

    /// <summary>Gets how many fixes were offered.</summary>
    public int OfferedCount { get; } = offeredCount;

    /// <summary>Gets the text of the main document.</summary>
    public string UpdatedText { get; } = updatedText;

    /// <summary>Returns the text of the only document with the given file name, such as one the fix added.</summary>
    /// <param name="name">The document name.</param>
    public async Task<string> DocumentText(string name) =>
        await Workspace.GetDocumentText(name).ConfigureAwait(false);
}
