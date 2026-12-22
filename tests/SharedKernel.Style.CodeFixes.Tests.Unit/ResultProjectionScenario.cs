using Microsoft.CodeAnalysis;
using SharedKernel.Results;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces that reference the Result library for the SKSTYLE019 code fix tests.</summary>
internal static class ResultProjectionScenario
{
    private const string DiagnosticId = "SKSTYLE019";

    /// <summary>Creates a nullable-enabled workspace that references the Result library.</summary>
    /// <param name="source">The source of the main document.</param>
    public static CodeFixWorkspace Create(string source) => CodeFixWorkspace.Create(source, new CodeFixWorkspaceOptions
    {
        AdditionalReferences = [MetadataReference.CreateFromFile(typeof(Result).Assembly.Location)],
        NullableContextOptions = NullableContextOptions.Enable,
    });

    /// <summary>A nullable-enabled project with a projection diagnostic at the first occurrence of the marker.</summary>
    /// <param name="source">The source of the main document.</param>
    /// <param name="marker">The text at which the diagnostic is created.</param>
    public static async Task<StyleFixScenario> AtMarker(string source, string marker)
    {
        var workspace = Create(source);
        return StyleFixScenario.For(workspace, await workspace.CreateDocumentDiagnostic(DiagnosticId, marker).ConfigureAwait(false));
    }
}
