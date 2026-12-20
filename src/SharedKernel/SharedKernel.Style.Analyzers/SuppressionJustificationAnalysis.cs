using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a <c>SuppressMessage</c> or <c>UnconditionalSuppressMessage</c> attribute without a real justification (SKSTYLE024).</summary>
internal static class SuppressionJustificationAnalysis
{
    /// <summary>The SKSTYLE024 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.SuppressionJustification,
        title: "Justify a suppressed diagnostic",
        messageFormat: "Give the suppression of '{0}' a Justification that explains it: {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A SuppressMessage or UnconditionalSuppressMessage attribute, including an assembly-level one in GlobalSuppressions.cs, must set Justification to a text that explains why the diagnostic does not apply. A missing, empty, or white-space justification and a configured placeholder such as <Pending> are reported. A constant is read through its value.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle024");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var attributes = new SuppressionAttributes(context.Compilation);
        context.RegisterSyntaxNodeAction(syntaxContext => Analyze(syntaxContext, attributes), SyntaxKind.Attribute);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, SuppressionAttributes attributes)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (!attributes.IsSuppression(attribute, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        var policy = JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
        if (policy.Reject(Text(context, SuppressionAttributes.Justification(attribute))) is { } rejection)
        {
            var checkId = Text(context, SuppressionAttributes.CheckId(attribute)) ?? "the diagnostic";
            context.ReportWrittenCode(Diagnostic.Create(Rule, attribute.GetLocation(), checkId, rejection));
        }
    }

    private static string? Text(SyntaxNodeAnalysisContext context, ExpressionSyntax? expression) =>
        expression is not null
        && context.SemanticModel.GetConstantValue(expression, context.CancellationToken) is { HasValue: true, Value: string value }
            ? value
            : null;
}
