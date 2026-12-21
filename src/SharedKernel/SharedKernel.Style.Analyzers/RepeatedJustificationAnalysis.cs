using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a justification that several suppressions or exemptions of a project repeat as a string literal (SKSTYLE034).</summary>
internal static class RepeatedJustificationAnalysis
{
    /// <summary>The SKSTYLE034 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.RepeatedJustification,
        title: "Declare a repeated justification once",
        messageFormat: "Declare the justification '{0}' once as a constant; {1} suppressions in this project repeat it",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A justification that more than one SuppressMessage, UnconditionalSuppressMessage or RuleExemption attribute of a project repeats as a string literal must be one constant, so its copies cannot drift apart. Texts are compared without surrounding white space. A missing, empty or placeholder justification is left to SKSTYLE024 and SKSTYLE029.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle034",
        customTags: [WellKnownDiagnosticTags.CompilationEnd]);

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var attributes = new SuppressionAttributes(context.Compilation);
        var literals = new ConcurrentBag<LiteralExpressionSyntax>();
        context.RegisterSyntaxNodeAction(
            syntaxContext =>
            {
                if (Find(syntaxContext, attributes) is { } literal)
                {
                    literals.Add(literal);
                }
            },
            SyntaxKind.Attribute);
        context.RegisterCompilationEndAction(end => Report(end, literals));
    }

    private static LiteralExpressionSyntax? Find(SyntaxNodeAnalysisContext context, SuppressionAttributes attributes)
    {
        var attribute = (AttributeSyntax)context.Node;
        var expression = attributes.IsSuppression(attribute, context.SemanticModel, context.CancellationToken)
            ? SuppressionAttributes.Justification(attribute)
            : SuppressionAttributes.IsExemption(attribute, context.SemanticModel, context.CancellationToken)
                ? SuppressionAttributes.Reason(attribute)
                : null;
        return expression is LiteralExpressionSyntax literal
            && literal.IsKind(SyntaxKind.StringLiteralExpression)
            && JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree).Reject(literal.Token.ValueText) is null
                ? literal
                : null;
    }

    private static void Report(CompilationAnalysisContext context, IEnumerable<LiteralExpressionSyntax> literals)
    {
        foreach (var group in literals.GroupBy(static literal => literal.Token.ValueText.Trim(), StringComparer.Ordinal))
        {
            var count = group.Count();
            if (count == 1)
            {
                continue;
            }

            foreach (var literal in group)
            {
                context.ReportWrittenCode(Diagnostic.Create(Rule, literal.GetLocation(), group.Key, count));
            }
        }
    }
}
