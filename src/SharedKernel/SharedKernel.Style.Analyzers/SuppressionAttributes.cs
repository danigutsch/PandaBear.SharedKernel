using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Recognizes the attributes that silence a rule and finds the arguments that name the rule and explain the decision.</summary>
/// <param name="compilation">The compilation whose attributes are read.</param>
internal sealed class SuppressionAttributes(Compilation compilation)
{
    private const string SuppressMessageName = "SuppressMessage";
    private const string UnconditionalSuppressMessageName = "UnconditionalSuppressMessage";
    private const string RuleExemptionName = "RuleExemption";

    private readonly INamedTypeSymbol? _suppressMessage =
        compilation.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.SuppressMessageAttribute");

    private readonly INamedTypeSymbol? _unconditionalSuppressMessage =
        compilation.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessageAttribute");

    /// <summary>Returns whether the attribute is a <c>SuppressMessage</c> or <c>UnconditionalSuppressMessage</c>.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="model">The semantic model of its tree.</param>
    /// <param name="ct">Cancels the binding.</param>
    internal bool IsSuppression(AttributeSyntax attribute, SemanticModel model, CancellationToken ct) =>
        AttributeSyntaxReader.MayName(attribute, SuppressMessageName, UnconditionalSuppressMessageName)
        && model.GetSymbolInfo(attribute, ct).Symbol is IMethodSymbol constructor
        && (SymbolEqualityComparer.Default.Equals(constructor.ContainingType, _suppressMessage)
            || SymbolEqualityComparer.Default.Equals(constructor.ContainingType, _unconditionalSuppressMessage));

    /// <summary>Returns whether the attribute is a <c>SharedKernel.CodeAnalysis.RuleExemption</c>.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="model">The semantic model of its tree.</param>
    /// <param name="ct">Cancels the binding.</param>
    internal static bool IsExemption(AttributeSyntax attribute, SemanticModel model, CancellationToken ct) =>
        AttributeSyntaxReader.MayName(attribute, RuleExemptionName)
        && model.GetSymbolInfo(attribute, ct).Symbol is IMethodSymbol constructor
        && RuleExemptions.IsExemptionAttribute(constructor.ContainingType);

    /// <summary>Returns the category argument of a suppression.</summary>
    /// <param name="suppression">The suppression attribute.</param>
    internal static ExpressionSyntax? Category(AttributeSyntax suppression) => AttributeSyntaxReader.Argument(suppression, "category", 0);

    /// <summary>Returns the rule argument of a suppression.</summary>
    /// <param name="suppression">The suppression attribute.</param>
    internal static ExpressionSyntax? CheckId(AttributeSyntax suppression) => AttributeSyntaxReader.Argument(suppression, "checkId", 1);

    /// <summary>Returns the justification of a suppression.</summary>
    /// <param name="suppression">The suppression attribute.</param>
    internal static ExpressionSyntax? Justification(AttributeSyntax suppression) => AttributeSyntaxReader.Property(suppression, "Justification");

    /// <summary>Returns the rule argument of an exemption.</summary>
    /// <param name="exemption">The exemption attribute.</param>
    internal static ExpressionSyntax? ExemptRule(AttributeSyntax exemption) => AttributeSyntaxReader.Argument(exemption, "ruleId", 0);

    /// <summary>Returns the reason of an exemption.</summary>
    /// <param name="exemption">The exemption attribute.</param>
    internal static ExpressionSyntax? Reason(AttributeSyntax exemption) => AttributeSyntaxReader.Argument(exemption, "reason", 1);
}
