using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a <c>RuleExemption</c> attribute without a rule identifier or a real reason (SKSTYLE029).</summary>
internal static class RuleExemptionAnalysis
{
    /// <summary>The SKSTYLE029 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.RuleExemptionReason,
        title: "Name the rule and explain a rule exemption",
        messageFormat: "Exemption from '{0}': {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A SharedKernel.CodeAnalysis.RuleExemption attribute must name a rule that reads exemptions (SKSTYLE021, SKSTYLE036, SKMED001 or SKMED020) and give a reason that explains why the rule does not apply. An empty or white-space rule identifier, a rule that would ignore the exemption, and a missing, empty, or white-space reason or a configured placeholder such as TODO, are reported. A constant is read through its value.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle029");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context) =>
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.Attribute);

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (!SuppressionAttributes.IsExemption(attribute, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        var ruleId = Text(context, SuppressionAttributes.ExemptRule(attribute));
        if (string.IsNullOrWhiteSpace(ruleId))
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, attribute.GetLocation(), string.Empty, "name the rule it exempts from"));
            return;
        }

        if (!RuleExemptions.IsHonored(ruleId!))
        {
            context.ReportWrittenCode(Diagnostic.Create(
                Rule,
                attribute.GetLocation(),
                ruleId!.Trim(),
                "no rule reads an exemption from it; only " + string.Join(", ", RuleExemptions.HonoringRules.Take(RuleExemptions.HonoringRules.Length - 1))
                    + " and " + RuleExemptions.HonoringRules[RuleExemptions.HonoringRules.Length - 1] + " do"));
            return;
        }

        var policy = JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
        if (policy.Reject(Text(context, SuppressionAttributes.Reason(attribute))) is { } rejection)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, attribute.GetLocation(), ruleId!.Trim(), "give a reason that explains it; " + rejection));
        }
    }

    private static string? Text(SyntaxNodeAnalysisContext context, ExpressionSyntax? expression) =>
        expression is not null
        && context.SemanticModel.GetConstantValue(expression, context.CancellationToken) is { HasValue: true, Value: string value }
            ? value
            : null;
}
