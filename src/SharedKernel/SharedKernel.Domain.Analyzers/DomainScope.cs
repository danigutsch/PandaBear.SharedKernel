using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Domain.Analyzers;

/// <summary>Decides which types of a compilation belong to the domain model.</summary>
/// <remarks>
/// In a domain-model project every type does. Elsewhere only a type that is an entity, an aggregate root or a value object by
/// its base types, or that is nested in one, belongs to it.
/// </remarks>
internal sealed class DomainScope
{
    private const string DomainProjectKey = "build_property.SharedKernelDomainProject";

    private static readonly ImmutableArray<string> ModelTypeNames =
    [
        "SharedKernel.Domain.IEntity`1",
        "SharedKernel.Domain.IAggregateRoot",
        "SharedKernel.Domain.ValueObject",
    ];

    private readonly ImmutableArray<INamedTypeSymbol> _modelTypes;

    /// <summary>Reads whether the compilation is a domain-model project and finds the types that mark a domain model.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="options">The global options, which hold the build properties the compiler can see.</param>
    internal DomainScope(Compilation compilation, AnalyzerConfigOptions options)
    {
        // The compiler sees the property only where the build makes it visible; it is then empty in a project that does not set it.
        IsDomainProject = !options.TryGetValue(DomainProjectKey, out var domainProject)
            || string.Equals(domainProject, "true", StringComparison.OrdinalIgnoreCase);
        _modelTypes = [.. ModelTypeNames.Select(compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>()];
    }

    /// <summary>Gets whether every type of the compilation belongs to the domain model.</summary>
    internal bool IsDomainProject { get; }

    /// <summary>Gets whether no type of the compilation can belong to the domain model.</summary>
    internal bool IsEmpty => !IsDomainProject && _modelTypes.IsEmpty;

    /// <summary>Returns whether a type belongs to the domain model.</summary>
    /// <param name="type">The type that declares the analyzed code, or <see langword="null"/> for code outside a type.</param>
    internal bool Contains(INamedTypeSymbol? type)
    {
        if (IsDomainProject)
        {
            return true;
        }

        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (IsModel(current))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsModel(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (IsModelType(current))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(IsModelType);
    }

    private bool IsModelType(INamedTypeSymbol type) => _modelTypes.Contains(type.OriginalDefinition, SymbolEqualityComparer.Default);
}
