extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces for <see cref="SuppressionConstantCodeFixTests"/>.</summary>
internal static class SuppressionConstantScenario
{
    private const string Constants = """
        namespace SharedKernel.CodeAnalysis
        {
            public static class RuleCategories
            {
                public const string Design = "Design";
                public const string Style = "Style";
                public const string Usage = "Usage";
            }

            public static class RuleIds
            {
                public const string CA1031 = "CA1031";
                public const string CA2213 = "CA2213";
                public const string SKSTYLE014 = "SKSTYLE014";
            }
        }
        """;

    /// <summary>Creates a workspace with the source and, unless told otherwise, the rule constants.</summary>
    /// <param name="source">The C# source of the main document.</param>
    /// <param name="declareConstants">Whether the project has the constants.</param>
    /// <param name="defaultUsings">The directives put before the source, or <see langword="null"/> for the common ones.</param>
    public static CodeFixWorkspace Create(string source, bool declareConstants = true, string? defaultUsings = null)
    {
        var workspace = CodeFixWorkspace.Create(
            source,
            new CodeFixWorkspaceOptions { DefaultUsings = defaultUsings ?? CodeFixWorkspaceOptions.CommonUsings });
        if (declareConstants)
        {
            _ = workspace.AddDocument(Constants, "Constants.cs");
        }

        return workspace;
    }

    /// <summary>Returns the SKSTYLE033 diagnostics in source order.</summary>
    /// <param name="workspace">The workspace to analyze.</param>
    public static async Task<IReadOnlyList<Diagnostic>> Diagnostics(CodeFixWorkspace workspace)
    {
        var analyzerDiagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        return
        [
            .. analyzerDiagnostics
                .Where(static diagnostic => diagnostic.Id == "SKSTYLE033")
                .OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start),
        ];
    }
}
