using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Testing.Analyzers;

/// <summary>
/// Decides whether an <c>ActivitySource.Name</c> comparison in a listener predicate names a source that the test cannot
/// compare by identity, because a referenced assembly (Npgsql, the framework, a SharedKernel package) creates it and no
/// accessible field or property of that assembly holds it. The name must be compared for equality, or as a prefix with
/// <c>StartsWith</c>, with either a static member of that assembly or a literal that is the name of that assembly or one of
/// its namespaces, as library sources are conventionally named. A namespace is owned only by assemblies that declare a type in
/// it that no generator or compiler emitted, and only that namespace of each owner is searched for an accessible source.
/// </summary>
internal static class ActivitySourceNameMatch
{
    private const string ActivitySourceType = "System.Diagnostics.ActivitySource";
    private const string GeneratedCodeAttribute = "System.CodeDom.Compiler.GeneratedCodeAttribute";
    private const string CompilerGeneratedAttribute = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";

    /// <summary>Returns true when the name read is matched against the name of a source that no accessible symbol holds.</summary>
    /// <param name="nameRead">The read of the listener parameter's <c>Name</c>.</param>
    /// <param name="compilation">The compilation that contains the predicate.</param>
    /// <param name="cancellationToken">A token that cancels the inspection.</param>
    public static bool NamesUnreachableSource(IPropertyReferenceOperation nameRead, Compilation compilation, CancellationToken cancellationToken)
    {
        if (Comparison(nameRead) is not (var compared, var prefix))
        {
            return false;
        }

        var scopes = Scopes(compilation, Unwrap(compared), prefix, cancellationToken);
        return scopes.Count > 0
            && !scopes.Exists(scope => SymbolEqualityComparer.Default.Equals(scope.ContainingAssembly, compilation.Assembly))
            && scopes.TrueForAll(scope => !HasAccessibleSource(scope, compilation));
    }

    private static (IOperation Compared, bool Prefix)? Comparison(IPropertyReferenceOperation nameRead)
    {
        IOperation current = nameRead;
        while (current.Parent is IConversionOperation conversion)
        {
            current = conversion;
        }

        return current.Parent switch
        {
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals } binary
                => (ReferenceEquals(binary.LeftOperand, current) ? binary.RightOperand : binary.LeftOperand, false),
            IArgumentOperation { Parent: IInvocationOperation { TargetMethod: { Name: "Equals", IsStatic: true, ContainingType.SpecialType: SpecialType.System_String } } invocation }
                when invocation.Arguments.Length >= 2
                => (ReferenceEquals(invocation.Arguments[0].Value, current) ? invocation.Arguments[1].Value : invocation.Arguments[0].Value, false),
            IInvocationOperation { TargetMethod: { Name: "Equals" or "StartsWith", IsStatic: false, ContainingType.SpecialType: SpecialType.System_String } } invocation
                when ReferenceEquals(invocation.Instance, current) && invocation.Arguments.Length > 0
                => (invocation.Arguments[0].Value, invocation.TargetMethod.Name == "StartsWith"),
            _ => null,
        };
    }

    private static IOperation Unwrap(IOperation operation)
    {
        while (operation is IConversionOperation conversion)
        {
            operation = conversion.Operand;
        }

        return operation;
    }

    /// <summary>
    /// Returns, for each assembly that owns the compared name, the namespace of that assembly to search for an accessible source:
    /// the whole assembly of a static member; the named namespace of an assembly whose name matches, or the whole assembly when it
    /// has no such namespace; and the named namespace of each assembly that declares a non-generated type in it.
    /// </summary>
    private static List<INamespaceSymbol> Scopes(Compilation compilation, IOperation compared, bool prefix, CancellationToken cancellationToken)
    {
        var member = compared switch
        {
            IFieldReferenceOperation { Field: { IsStatic: true } field } => (ISymbol)field,
            IPropertyReferenceOperation { Property: { IsStatic: true } property } => property,
            _ => null,
        };
        if (member is { ContainingAssembly: { } assembly })
        {
            return [assembly.GlobalNamespace];
        }

        if (compared.ConstantValue is not { HasValue: true, Value: string name } || name.Length == 0)
        {
            return [];
        }

        var scopes = compilation.SourceModule.ReferencedAssemblySymbols
            .Where(owner => string.Equals(owner.Identity.Name, name, StringComparison.Ordinal)
                || (prefix && owner.Identity.Name.StartsWith(name + ".", StringComparison.Ordinal)))
            .Select(owner => NamespaceNamed(owner.GlobalNamespace, name) ?? owner.GlobalNamespace)
            .ToList();
        if (NamespaceNamed(compilation.GlobalNamespace, name) is { } named)
        {
            scopes.AddRange(named.ConstituentNamespaces.Where(part => DeclaresAuthoredType(part, cancellationToken)));
        }

        return [.. scopes.Distinct<INamespaceSymbol>(SymbolEqualityComparer.Default)];
    }

    private static bool DeclaresAuthoredType(INamespaceSymbol @namespace, CancellationToken cancellationToken) =>
        @namespace.GetTypeMembers().Any(type => !IsGenerated(type, cancellationToken))
        || @namespace.GetNamespaceMembers().Any(member => DeclaresAuthoredType(member, cancellationToken));

    /// <summary>
    /// Returns true for a type that a source generator or the compiler emitted: a file-local type, whose metadata name cannot be
    /// referenced; a type marked <c>GeneratedCode</c> or <c>CompilerGenerated</c>; or a source type declared only in generated files.
    /// </summary>
    private static bool IsGenerated(INamedTypeSymbol type, CancellationToken cancellationToken) =>
        !type.CanBeReferencedByName
        || type.IsFileLocal
        || (type.DeclaringSyntaxReferences.Length > 0
            && type.DeclaringSyntaxReferences.All(reference => GeneratedSource.Is(reference.SyntaxTree, cancellationToken)))
        || type.GetAttributes().Any(static attribute => attribute.AttributeClass?.ToDisplayString() is GeneratedCodeAttribute or CompilerGeneratedAttribute);

    private static INamespaceSymbol? NamespaceNamed(INamespaceSymbol global, string name)
    {
        var current = global;
        foreach (var part in name.Split('.'))
        {
            current = current.GetNamespaceMembers().FirstOrDefault(member => string.Equals(member.Name, part, StringComparison.Ordinal));
            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    private static bool HasAccessibleSource(INamespaceSymbol @namespace, Compilation compilation) =>
        @namespace.GetTypeMembers().Any(type => HasAccessibleSource(type, compilation))
        || @namespace.GetNamespaceMembers().Any(member => HasAccessibleSource(member, compilation));

    private static bool HasAccessibleSource(INamedTypeSymbol type, Compilation compilation) =>
        compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
        && (type.GetMembers().Any(member => IsSourceMember(member) && compilation.IsSymbolAccessibleWithin(member, compilation.Assembly))
            || type.GetTypeMembers().Any(nested => HasAccessibleSource(nested, compilation)));

    private static bool IsSourceMember(ISymbol member) => member switch
    {
        IFieldSymbol field => field.Type.ToDisplayString() == ActivitySourceType,
        IPropertySymbol property => property.Type.ToDisplayString() == ActivitySourceType,
        _ => false,
    };
}
