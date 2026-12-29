using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports a static key or hash object that threads would share (SKTEST029).</summary>
internal static class SharedCryptographyAnalysis
{
    /// <summary>The SKTEST029 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        TestingDiagnosticIds.SharedCryptographyObject,
        title: "Do not share a key or hash object between threads",
        messageFormat: "'{0}' shares an object of type '{1}' between threads, but it is not thread-safe; share the exported key or the bytes and create the object where it is used",
        category: TestingAnalyzer.TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The instance members of the key and hash types of System.Security.Cryptography are not thread-safe. On Windows, RSA.Create(int) generates its key at the first use, so two threads that reach a shared instance at that moment can each see another key. Tests run in parallel, so a static instance, also inside a Lazy<T>, fails now and then. Export the key in the factory, share the text or the bytes, and import them into a new object for each use. A [ThreadStatic] field is not reported.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest029");

    private static readonly ImmutableArray<string> SharedStateTypes =
    [
        "System.Security.Cryptography.AsymmetricAlgorithm",
        "System.Security.Cryptography.SymmetricAlgorithm",
        "System.Security.Cryptography.HashAlgorithm",
        "System.Security.Cryptography.IncrementalHash",
    ];

    /// <summary>Registers the analysis for a compilation that can use the cryptography types.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        ImmutableArray<INamedTypeSymbol> types = [.. SharedStateTypes.Select(compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>()];
        if (types.IsEmpty)
        {
            return;
        }

        var lazy = compilation.GetTypeByMetadataName("System.Lazy`1");
        var threadStatic = compilation.GetTypeByMetadataName("System.ThreadStaticAttribute");
        context.RegisterSymbolAction(symbolContext => Analyze(symbolContext, types, lazy, threadStatic), SymbolKind.Field, SymbolKind.Property);
    }

    private static void Analyze(SymbolAnalysisContext context, ImmutableArray<INamedTypeSymbol> types, INamedTypeSymbol? lazy, INamedTypeSymbol? threadStatic)
    {
        // The compiler reports no symbol action for the hidden field of an automatic property, so the property leads to it.
        var field = context.Symbol as IFieldSymbol ?? context.Symbol.ContainingType.GetMembers().OfType<IFieldSymbol>()
            .FirstOrDefault(candidate => SymbolEqualityComparer.Default.Equals(candidate.AssociatedSymbol, context.Symbol));
        if (field is not { IsStatic: true } || field.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, threadStatic)))
        {
            return;
        }

        var value = field.Type is INamedTypeSymbol { TypeArguments.Length: 1 } generic && SymbolEqualityComparer.Default.Equals(generic.OriginalDefinition, lazy)
            ? generic.TypeArguments[0]
            : field.Type;
        if (IsShared(value, types))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Symbol.Locations[0], context.Symbol.Name, value.Name));
        }
    }

    private static bool IsShared(ITypeSymbol type, ImmutableArray<INamedTypeSymbol> types)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (types.Contains(current, SymbolEqualityComparer.Default))
            {
                return true;
            }
        }

        return false;
    }
}
