using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a <c>RuleExemption</c> attribute without a rule identifier or a real reason (SKSTYLE029).</summary>
internal static class RuleExemptionAnalysis
{
    private const string AttributeName = "RuleExemption";

    /// <summary>The SKSTYLE029 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.RuleExemptionReason,
        title: "Name the rule and explain a rule exemption",
        messageFormat: "Exemption from '{0}': {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A SharedKernel.CodeAnalysis.RuleExemption attribute must name a rule that reads exemptions (SKSTYLE021, SKMED001 or SKMED020) and give a reason that explains why the rule does not apply. An empty or white-space rule identifier, a rule that would ignore the exemption, and a missing, empty, or white-space reason or a configured placeholder such as TODO, are reported. A constant is read through its value.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle029");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context) =>
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.Attribute);

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (!MayNameExemption(attribute)
            || context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is not IMethodSymbol constructor
            || !RuleExemptions.IsExemptionAttribute(constructor.ContainingType))
        {
            return;
        }

        var arguments = attribute.ArgumentList?.Arguments ?? default;
        var ruleId = Text(context, arguments, 0);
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
        if (policy.Reject(Text(context, arguments, 1)) is { } rejection)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, attribute.GetLocation(), ruleId!.Trim(), "give a reason that explains it; " + rejection));
        }
    }

    // The constructor takes the rule and the reason in this order; a named argument such as reason: can stand anywhere.
    private static string? Text(SyntaxNodeAnalysisContext context, SeparatedSyntaxList<AttributeArgumentSyntax> arguments, int ordinal)
    {
        var name = ordinal == 0 ? "ruleId" : "reason";
        var argument = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == name)
            ?? arguments.Where(static argument => argument.NameColon is null && argument.NameEquals is null).ElementAtOrDefault(ordinal);
        return argument is not null
            && context.SemanticModel.GetConstantValue(argument.Expression, context.CancellationToken) is { HasValue: true, Value: string value }
            ? value
            : null;
    }

    // Binding every attribute would be wasteful; an exemption is named directly or through a using alias in the same file.
    private static bool MayNameExemption(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return name is AttributeName or AttributeName + "Attribute"
            || attribute.SyntaxTree.GetRoot().DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<UsingDirectiveSyntax>()
                .Any(directive => directive.Alias?.Name.Identifier.ValueText == name);
    }
}
