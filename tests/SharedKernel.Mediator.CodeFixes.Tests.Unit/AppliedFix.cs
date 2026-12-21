using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Mediator.CodeFixes.Tests.Unit;

/// <summary>The state of the workspace after a mediator code fix was applied.</summary>
internal sealed class AppliedFix
{
    private readonly ILookup<string, string> _documents;
    private readonly ILookup<string, string> _generatedSources;

    private AppliedFix(
        string updatedText,
        ILookup<string, string> documents,
        ImmutableArray<Diagnostic> generatorDiagnostics,
        ILookup<string, string> generatedSources)
    {
        UpdatedText = updatedText;
        _documents = documents;
        GeneratorDiagnostics = generatorDiagnostics;
        _generatedSources = generatedSources;
    }

    /// <summary>Gets the text of the main document.</summary>
    public string UpdatedText { get; }

    /// <summary>Gets the diagnostics of the mediator generator.</summary>
    public ImmutableArray<Diagnostic> GeneratorDiagnostics { get; }

    /// <summary>Returns the text of the only document with the given file name.</summary>
    /// <param name="name">The document name.</param>
    public string DocumentText(string name) => _documents[name].Single();

    /// <summary>Returns the only generated source with the given hint name.</summary>
    /// <param name="hintName">The hint name.</param>
    public string GeneratedSource(string hintName) => _generatedSources[hintName].Single();

    /// <summary>Reads the current state of the workspace.</summary>
    /// <param name="workspace">The workspace the fix was applied to.</param>
    public static async Task<AppliedFix> Read(CodeFixWorkspace workspace)
    {
        var documents = new List<(string Name, string Text)>();
        foreach (var document in workspace.Workspace.CurrentSolution.Projects.SelectMany(static project => project.Documents))
        {
            var text = await document.GetTextAsync().ConfigureAwait(false);
            documents.Add((document.Name, text.ToString()));
        }

        var generator = await workspace.RunGenerator().ConfigureAwait(false);
        return new AppliedFix(
            await workspace.GetDocumentText().ConfigureAwait(false),
            documents.ToLookup(static document => document.Name, static document => document.Text, StringComparer.Ordinal),
            generator.Diagnostics,
            generator.GeneratedSources.ToLookup(static source => source.HintName, static source => source.SourceText.ToString(), StringComparer.Ordinal));
    }
}
