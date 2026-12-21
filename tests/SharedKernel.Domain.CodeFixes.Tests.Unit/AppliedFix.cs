using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Domain.CodeFixes.Tests.Unit;

/// <summary>The fix that was applied and the state of the workspace after it.</summary>
internal sealed class AppliedFix
{
    private readonly ILookup<string, string> _documents;

    private AppliedFix(CodeAction action, string updatedText, ILookup<string, string> documents, IReadOnlyList<Diagnostic> compilationErrors)
    {
        Title = action.Title;
        EquivalenceKey = action.EquivalenceKey;
        UpdatedText = updatedText;
        _documents = documents;
        CompilationErrors = compilationErrors;
    }

    /// <summary>Gets the title of the applied fix.</summary>
    public string Title { get; }

    /// <summary>Gets the equivalence key of the applied fix.</summary>
    public string? EquivalenceKey { get; }

    /// <summary>Gets the text of the main document.</summary>
    public string UpdatedText { get; }

    /// <summary>Gets the compiler errors after the fix.</summary>
    public IReadOnlyList<Diagnostic> CompilationErrors { get; }

    /// <summary>Returns the text of the only document with the given file name.</summary>
    /// <param name="name">The document name.</param>
    public string DocumentText(string name) => _documents[name].Single();

    /// <summary>Reads the current state of the workspace.</summary>
    /// <param name="workspace">The workspace the fix was applied to.</param>
    /// <param name="action">The applied fix.</param>
    public static async Task<AppliedFix> Read(CodeFixWorkspace workspace, CodeAction action)
    {
        var documents = new List<(string Name, string Text)>();
        foreach (var document in workspace.Project.Documents)
        {
            var text = await document.GetTextAsync().ConfigureAwait(false);
            documents.Add((document.Name, text.ToString()));
        }

        var diagnostics = await workspace.GetCompilationDiagnostics().ConfigureAwait(false);
        return new AppliedFix(
            action,
            await workspace.GetDocumentText().ConfigureAwait(false),
            documents.ToLookup(static document => document.Name, static document => document.Text, StringComparer.Ordinal),
            [.. diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)]);
    }
}
