using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers;

/// <summary>Finds the constants of <c>PandaBear.SharedKernel.CodeAnalysis</c> that name rules and their categories. The code fixes link this file.</summary>
internal sealed class SuppressionConstants
{
    /// <summary>The diagnostic property that holds the constant to use, such as <c>RuleIds.CA1031</c>, for the code fix.</summary>
    internal const string DiagnosticProperty = "Constant";

    /// <summary>The namespace of the constants.</summary>
    internal const string Namespace = "SharedKernel.CodeAnalysis";

    private const string RuleCategories = "RuleCategories";
    private const string RuleIds = "RuleIds";

    private readonly INamedTypeSymbol _categories;
    private readonly INamedTypeSymbol _ids;

    private SuppressionConstants(INamedTypeSymbol categories, INamedTypeSymbol ids)
    {
        _categories = categories;
        _ids = ids;
    }

    /// <summary>Returns the constants a compilation can use, or <see langword="null"/> when it does not reference them.</summary>
    /// <param name="compilation">The compilation.</param>
    internal static SuppressionConstants? Find(Compilation compilation) =>
        compilation.GetTypeByMetadataName(Namespace + "." + RuleCategories) is { } categories
        && compilation.GetTypeByMetadataName(Namespace + "." + RuleIds) is { } ids
            ? new SuppressionConstants(categories, ids)
            : null;

    /// <summary>Returns <c>RuleCategories.&lt;name&gt;</c> for a category, or <see langword="null"/> when no constant has the value.</summary>
    /// <param name="category">The category, such as <c>Design</c>.</param>
    internal string? Category(string category) => Reference(_categories, RuleCategories, category, StringComparison.Ordinal);

    /// <summary>Returns <c>RuleIds.&lt;id&gt;</c> for a rule, or <see langword="null"/> when no constant has the value.</summary>
    /// <param name="checkId">The rule identifier, with or without a title after a colon, such as <c>CA1031:Do not catch general exception types</c>.</param>
    internal string? Rule(string checkId) => Reference(_ids, RuleIds, checkId.Split(':')[0].Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the constant with its namespace, for code that may not import it.</summary>
    /// <param name="constant">A result of <see cref="Category"/> or <see cref="Rule"/>.</param>
    internal static string Qualify(string constant) => Namespace + "." + constant;

    private static string? Reference(INamedTypeSymbol type, string typeName, string value, StringComparison comparison)
    {
        var field = type.GetMembers().OfType<IFieldSymbol>()
            .FirstOrDefault(field => field is { IsConst: true, ConstantValue: string constant } && string.Equals(constant, value, comparison));
        return field is null ? null : typeName + "." + field.Name;
    }
}
