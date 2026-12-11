using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers;

/// <summary>
/// Recognizes xUnit test methods: methods marked with <c>Xunit.FactAttribute</c>, <c>Xunit.TheoryAttribute</c>, or an attribute
/// derived from them, such as a named skip condition like <c>[LinuxFact]</c>.
/// </summary>
internal static class XunitTestMethods
{
    /// <summary>Returns whether <paramref name="method"/> carries <c>Xunit.FactAttribute</c> or an attribute derived from it.</summary>
    public static bool IsTest(IMethodSymbol method) =>
        method.GetAttributes().Any(static attribute => IsFactAttribute(attribute.AttributeClass));

    private static bool IsFactAttribute(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current is { Name: "FactAttribute", ContainingNamespace: { Name: "Xunit", ContainingNamespace.IsGlobalNamespace: true } })
            {
                return true;
            }
        }

        return false;
    }
}
