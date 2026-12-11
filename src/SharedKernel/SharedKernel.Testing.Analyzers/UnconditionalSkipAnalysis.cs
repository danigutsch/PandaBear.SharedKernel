using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports a test or data row that is skipped without a <c>SkipUnless</c> or <c>SkipWhen</c> condition (SKTEST025).</summary>
internal static class UnconditionalSkipAnalysis
{
    /// <summary>The name of the skip reason property and assertion.</summary>
    internal const string SkipProperty = "Skip";
    /// <summary>The name of the property and assertion that skip unless a condition holds.</summary>
    internal const string SkipUnlessProperty = "SkipUnless";
    /// <summary>The name of the property and assertion that skip when a condition holds.</summary>
    internal const string SkipWhenProperty = "SkipWhen";

    /// <summary>The SKTEST025 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        TestingDiagnosticIds.UnconditionalSkip,
        title: "Skip a test only under a condition",
        messageFormat: "{0} skips the test unconditionally; skip it only under a condition with {1}, or delete or fix the test",
        category: TestingAnalyzer.TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A test that is always skipped never runs, so the behavior it describes is no longer checked. Name the condition under which the test cannot run with SkipUnless or SkipWhen on the attribute, or with Assert.SkipUnless or Assert.SkipWhen in the body.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest025");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        var fact = compilation.GetTypeByMetadataName("Xunit.FactAttribute");
        if (fact is null)
        {
            return;
        }

        var dataInterface = compilation.GetTypeByMetadataName("Xunit.v3.IDataAttribute");
        var legacyData = compilation.GetTypeByMetadataName("Xunit.Sdk.DataAttribute");
        context.RegisterSymbolAction(
            symbolContext => AnalyzeSkipAttributes(symbolContext, fact, dataInterface, legacyData),
            SymbolKind.Method);
        AssertSkipAnalysis.Register(context);
        DataRowSkipAnalysis.Register(context);
    }

    private static void AnalyzeSkipAttributes(
        SymbolAnalysisContext context,
        INamedTypeSymbol fact,
        INamedTypeSymbol? dataInterface,
        INamedTypeSymbol? legacyData)
    {
        foreach (var attribute in context.Symbol.GetAttributes())
        {
            if (attribute.AttributeClass is not { } attributeClass
                || !IsSkippableXunitAttribute(attributeClass, fact, dataInterface, legacyData)
                || !IsUnconditionallySkipped(attribute)
                || MaySkipConditionally(attributeClass, context.CancellationToken)
                || attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken) is not { } syntax)
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                syntax.GetLocation(),
                $"[{attributeClass.Name.Replace("Attribute", string.Empty)}(Skip = ...)]",
                "SkipUnless or SkipWhen"));
        }
    }

    private static bool IsSkippableXunitAttribute(INamedTypeSymbol attributeClass, INamedTypeSymbol fact, INamedTypeSymbol? dataInterface, INamedTypeSymbol? legacyData)
    {
        return DerivesFrom(attributeClass, fact)
            || (legacyData is not null && DerivesFrom(attributeClass, legacyData))
            || (dataInterface is not null && attributeClass.AllInterfaces.Contains(dataInterface, SymbolEqualityComparer.Default));
    }

    private static bool IsUnconditionallySkipped(AttributeData attribute)
    {
        var skipped = false;
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Value.Kind != TypedConstantKind.Primitive || argument.Value.Value is not string)
            {
                continue;
            }

            if (argument.Key is SkipUnlessProperty or SkipWhenProperty)
            {
                return false;
            }

            skipped |= argument.Key == SkipProperty;
        }

        return skipped;
    }

    // A derived attribute such as [LinuxFact] can set SkipUnless or SkipWhen in its constructor, and a Skip at the usage site then
    // only replaces the message. Constructors declared in this compilation are read; a derived attribute from a referenced
    // assembly hides its constructor body, so it is trusted rather than guessed at.
    private static bool MaySkipConditionally(INamedTypeSymbol attributeClass, CancellationToken cancellationToken)
    {
        for (var type = attributeClass; type is not null && !IsXunitType(type); type = type.BaseType)
        {
            if (type.DeclaringSyntaxReferences.IsEmpty)
            {
                return true;
            }

            var assignsCondition = type.InstanceConstructors
                .SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
                .Select(reference => reference.GetSyntax(cancellationToken))
                .SelectMany(static constructor => constructor.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                .Any(static assignment => assignment.Left is IdentifierNameSyntax { Identifier.ValueText: SkipUnlessProperty or SkipWhenProperty }
                    or MemberAccessExpressionSyntax { Name.Identifier.ValueText: SkipUnlessProperty or SkipWhenProperty });
            if (assignsCondition)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsXunitType(INamedTypeSymbol type) =>
        type.ContainingAssembly?.Name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) == true;

    private static bool DerivesFrom(INamedTypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
