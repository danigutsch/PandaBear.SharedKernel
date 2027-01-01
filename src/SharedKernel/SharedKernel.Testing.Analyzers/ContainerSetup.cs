using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Recognizes the operations that set up a service container.</summary>
internal static class ContainerSetup
{
    private const string DependencyInjectionNamespace = "Microsoft.Extensions.DependencyInjection.";

    /// <summary>Returns whether the call is an extension method of a library on the container or its builder.</summary>
    /// <param name="target">The called method.</param>
    /// <param name="compilation">The compilation of the test project.</param>
    public static bool IsLibraryMethodUnderTest(IMethodSymbol target, Compilation compilation)
    {
        var method = target.ReducedFrom ?? target;
        return method.IsExtensionMethod
            && !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly)
            && !method.ContainingAssembly.Name.StartsWith("Microsoft.", StringComparison.Ordinal)
            && IsContainerOrItsBuilder(method.Parameters[0].Type, compilation);
    }

    private static bool IsContainerOrItsBuilder(ITypeSymbol receiver, Compilation compilation) =>
        IsMetadataType(receiver, compilation, DependencyInjectionNamespace + "IServiceCollection")
        || IsMetadataType(receiver, compilation, "System.IServiceProvider")
        || receiver.GetMembers("Services").OfType<IPropertySymbol>().Any(property =>
            IsMetadataType(property.Type, compilation, DependencyInjectionNamespace + "IServiceCollection"));

    /// <summary>Returns the name to report when the operation creates a container or opens a scope, otherwise null.</summary>
    /// <param name="operation">The operation to check.</param>
    /// <param name="compilation">The compilation of the test project.</param>
    public static string? ReportedName(IOperation operation, Compilation compilation) => operation switch
    {
        IObjectCreationOperation creation when IsMetadataType(creation.Type, compilation, DependencyInjectionNamespace + "ServiceCollection") => "ServiceCollection",
        IInvocationOperation invocation when BuildsProviderOrOpensScope(invocation.TargetMethod, compilation) => invocation.TargetMethod.Name,
        _ => null
    };

    private static bool BuildsProviderOrOpensScope(IMethodSymbol target, Compilation compilation)
    {
        var method = target.ReducedFrom ?? target;
        var owner = method.ContainingType;
        return method.Name switch
        {
            "BuildServiceProvider" => IsMetadataType(owner, compilation, DependencyInjectionNamespace + "ServiceCollectionContainerBuilderExtensions"),
            "CreateScope" or "CreateAsyncScope" => IsMetadataType(owner, compilation, DependencyInjectionNamespace + "ServiceProviderServiceExtensions")
                || ImplementsInterfaceMember(method, compilation, DependencyInjectionNamespace + "IServiceScopeFactory"),
            _ => false
        };
    }

    private static bool IsMetadataType(ITypeSymbol? type, Compilation compilation, string metadataName) =>
        compilation.GetTypeByMetadataName(metadataName) is { } known && SymbolEqualityComparer.Default.Equals(type, known);

    private static bool ImplementsInterfaceMember(IMethodSymbol method, Compilation compilation, string metadataName)
    {
        if (compilation.GetTypeByMetadataName(metadataName) is not { } contract)
        {
            return false;
        }

        var owner = method.ContainingType;
        return SymbolEqualityComparer.Default.Equals(owner, contract)
            || contract.GetMembers(method.Name).OfType<IMethodSymbol>().Any(member => SymbolEqualityComparer.Default.Equals(
                owner.FindImplementationForInterfaceMember(member)?.OriginalDefinition, method.OriginalDefinition));
    }
}
