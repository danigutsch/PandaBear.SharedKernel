using Microsoft.CodeAnalysis;

namespace SharedKernel.Analyzers;

/// <summary>
/// Reads <c>SharedKernel.CodeAnalysis.RuleExemptionAttribute</c>, which exempts a type or member and the code declared inside
/// it from one rule. The analyzer and generator packages whose rules honor it link this one source file.
/// </summary>
internal static class RuleExemptions
{
    /// <summary>The rules that read an exemption: SKSTYLE021, SKSTYLE036, SKMED001 and SKMED020.</summary>
    internal static readonly string[] HonoringRules = ["SKSTYLE021", "SKSTYLE036", "SKMED001", "SKMED020"];

    /// <summary>Returns whether a rule reads an exemption, comparing the trimmed identifier without regard to case.</summary>
    /// <param name="ruleId">The identifier that an exemption names.</param>
    internal static bool IsHonored(string ruleId) =>
        HonoringRules.Any(rule => string.Equals(rule, ruleId.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns whether the symbol, or a member or type that contains it, carries an exemption from the rule with a reason that
    /// is not empty or white space.
    /// </summary>
    /// <param name="symbol">The declaration the rule would report, or the symbol that encloses the reported code.</param>
    /// <param name="ruleId">The identifier of the rule.</param>
    internal static bool Exempts(ISymbol? symbol, string ruleId)
    {
        for (var current = symbol; current is not null and not INamespaceSymbol; current = current.ContainingSymbol)
        {
            if (Declares(current, ruleId) || current is IMethodSymbol { AssociatedSymbol: { } property } && Declares(property, ruleId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether the attribute is a <c>RuleExemptionAttribute</c>.</summary>
    /// <param name="attribute">The attribute class, or <see langword="null"/> when it did not bind.</param>
    internal static bool IsExemptionAttribute(INamedTypeSymbol? attribute) =>
        attribute is
        {
            Name: "RuleExemptionAttribute",
            ContainingNamespace:
            {
                Name: "CodeAnalysis",
                ContainingNamespace: { Name: "SharedKernel", ContainingNamespace.IsGlobalNamespace: true },
            },
        };

    private static bool Declares(ISymbol symbol, string ruleId) =>
        symbol.GetAttributes().Any(attribute =>
            IsExemptionAttribute(attribute.AttributeClass)
            && attribute.ConstructorArguments.Length == 2
            && attribute.ConstructorArguments[0].Value is string id
            && string.Equals(id.Trim(), ruleId, StringComparison.OrdinalIgnoreCase)
            && attribute.ConstructorArguments[1].Value is string reason
            && !string.IsNullOrWhiteSpace(reason));
}
