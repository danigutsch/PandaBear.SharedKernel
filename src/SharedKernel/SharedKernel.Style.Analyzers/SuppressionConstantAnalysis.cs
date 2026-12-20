using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a suppression or exemption that names its rule or category with a string literal (SKSTYLE033).</summary>
internal static class SuppressionConstantAnalysis
{
    private const string MissingConstants = "a constant; the PandaBear.SharedKernel.CodeAnalysis package declares RuleCategories and RuleIds";

    /// <summary>The SKSTYLE033 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.SuppressionLiteral,
        title: "Name a suppressed rule and its category through constants",
        messageFormat: "Replace {0} with {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The category and rule of a SuppressMessage or UnconditionalSuppressMessage attribute, and the rule of a RuleExemption, must be constants, such as RuleCategories.Design and RuleIds.CA1031 from PandaBear.SharedKernel.CodeAnalysis. The compiler ignores a misspelled category and silently suppresses nothing for a misspelled rule. A rule that RuleIds does not declare may stay a literal.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle033");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var attributes = new SuppressionAttributes(context.Compilation);
        var constants = SuppressionConstants.Find(context.Compilation);
        context.RegisterSyntaxNodeAction(syntaxContext => Analyze(syntaxContext, attributes, constants), SyntaxKind.Attribute);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, SuppressionAttributes attributes, SuppressionConstants? constants)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (attributes.IsSuppression(attribute, context.SemanticModel, context.CancellationToken))
        {
            CheckCategory(context, SuppressionAttributes.Category(attribute), constants);
            CheckRule(context, SuppressionAttributes.CheckId(attribute), constants);
        }
        else if (SuppressionAttributes.IsExemption(attribute, context.SemanticModel, context.CancellationToken))
        {
            CheckRule(context, SuppressionAttributes.ExemptRule(attribute), constants);
        }
    }

    private static void CheckCategory(SyntaxNodeAnalysisContext context, ExpressionSyntax? expression, SuppressionConstants? constants)
    {
        if (Literal(expression) is { } literal)
        {
            var constant = constants?.Category(literal.Token.ValueText);
            Report(context, literal, constant, constants is null ? MissingConstants : "a constant, such as one of RuleCategories");
        }
    }

    private static void CheckRule(SyntaxNodeAnalysisContext context, ExpressionSyntax? expression, SuppressionConstants? constants)
    {
        if (Literal(expression) is { } literal
            && (constants is null || constants.Rule(literal.Token.ValueText) is not null))
        {
            Report(context, literal, constants?.Rule(literal.Token.ValueText), MissingConstants);
        }
    }

    private static void Report(SyntaxNodeAnalysisContext context, LiteralExpressionSyntax literal, string? constant, string advice)
    {
        var properties = constant is null
            ? ImmutableDictionary<string, string?>.Empty
            : ImmutableDictionary<string, string?>.Empty.Add(SuppressionConstants.DiagnosticProperty, constant);
        context.ReportWrittenCode(Diagnostic.Create(Rule, literal.GetLocation(), properties, literal.Token.Text, constant ?? advice));
    }

    private static LiteralExpressionSyntax? Literal(ExpressionSyntax? expression) =>
        expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) ? literal : null;
}
