using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Reports a <c>#pragma warning disable</c> without a trailing justification comment (SKSTYLE025) and one inside the file's code
/// that no later directive restores (SKSTYLE026).
/// </summary>
internal static class PragmaWarningAnalysis
{
    /// <summary>The SKSTYLE025 descriptor.</summary>
    internal static readonly DiagnosticDescriptor JustificationRule = new(
        StyleDiagnosticIds.PragmaJustification,
        title: "Justify a disabled warning",
        messageFormat: "Explain in a comment after '#pragma warning disable {0}' on the same line why the warning does not apply: {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A '#pragma warning disable' directive must end with a '//' comment on the same line that explains why the warning does not apply. An empty comment and a configured placeholder are reported. Restore directives need no comment.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle025");

    /// <summary>The SKSTYLE026 descriptor.</summary>
    internal static readonly DiagnosticDescriptor UnrestoredRule = new(
        StyleDiagnosticIds.UnrestoredPragma,
        title: "Restore a disabled warning in the same file",
        messageFormat: "'#pragma warning disable {0}' stays in effect to the end of the file; add '#pragma warning restore' after the code that needs it",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A '#pragma warning disable' directive inside a file's code should be followed by a matching restore, so the suppression covers only the code that needs it. A disable before the file's first namespace, type, or statement is a deliberate whole-file scope and needs no restore.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle026");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context) =>
        context.RegisterSyntaxTreeAction(Analyze);

    private static void Analyze(SyntaxTreeAnalysisContext context)
    {
        var root = context.Tree.GetRoot(context.CancellationToken);
        if (!root.ContainsDirectives)
        {
            return;
        }

        var policy = JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Tree);
        for (var directive = root.GetFirstDirective(); directive is not null; directive = directive.GetNextDirective())
        {
            if (directive is PragmaWarningDirectiveTriviaSyntax pragma
                && pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword)
                && policy.Reject(TrailingComment(pragma)) is { } rejection)
            {
                context.ReportWrittenCode(Diagnostic.Create(JustificationRule, pragma.GetLocation(), DescribeCodes(PragmaWarningScope.Codes(pragma)), rejection));
            }
        }

        foreach (var (pragma, codes) in PragmaWarningScope.Unrestored(root))
        {
            context.ReportWrittenCode(Diagnostic.Create(UnrestoredRule, pragma.GetLocation(), DescribeCodes(codes)));
        }
    }

    /// <summary>Returns the text of the <c>//</c> comment that ends a directive, or <see langword="null"/> when it has none.</summary>
    private static string? TrailingComment(DirectiveTriviaSyntax directive) =>
        directive.DescendantTrivia()
            .Where(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
            .Select(JustificationPolicy.CommentText)
            .FirstOrDefault();

    private static string DescribeCodes(IEnumerable<string> codes)
    {
        var listed = codes.Where(static code => code != PragmaWarningScope.AllWarnings).ToArray();
        return listed.Length == 0 ? "(all warnings)" : string.Join(", ", listed);
    }
}
