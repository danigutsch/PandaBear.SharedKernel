using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers;

/// <summary>Recognizes code whose shape is what a benchmark measures.</summary>
internal static class BenchmarkCode
{
    /// <summary>Returns whether a symbol is declared in a type that holds benchmarks, or in a type nested in one.</summary>
    /// <param name="symbol">The analyzed member or function.</param>
    /// <returns><see langword="true"/> when an enclosing type declares a method with the BenchmarkDotNet attribute.</returns>
    internal static bool Contains(ISymbol? symbol)
    {
        for (var type = symbol?.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.GetMembers().OfType<IMethodSymbol>().Any(IsBenchmark))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns whether the compilation can declare benchmarks, which makes it a benchmark project without other callers.</summary>
    /// <param name="compilation">The compilation to search, with every assembly it references.</param>
    internal static bool DeclaresBenchmarks(Compilation compilation) =>
        !compilation.GetTypesByMetadataName("BenchmarkDotNet.Attributes.BenchmarkAttribute").IsEmpty;

    private static bool IsBenchmark(IMethodSymbol method) =>
        method.GetAttributes().Any(static attribute => attribute.AttributeClass is
        {
            Name: "BenchmarkAttribute",
            ContainingNamespace: { Name: "Attributes", ContainingNamespace: { Name: "BenchmarkDotNet", ContainingNamespace.IsGlobalNamespace: true } },
        });
}
