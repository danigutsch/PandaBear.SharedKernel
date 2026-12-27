using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers;

/// <summary>Recognizes a member that a type of another assembly declares without a task, which cannot become asynchronous in this one.</summary>
internal static class SynchronousContract
{
    /// <summary>Returns whether the member overrides or implements a member of another assembly that returns no task.</summary>
    /// <param name="symbol">The member, or an accessor of it.</param>
    internal static bool Requires(ISymbol symbol)
    {
        var member = symbol is IMethodSymbol { AssociatedSymbol: { } accessorOwner } ? accessorOwner : symbol;
        return Contracts(member).Any(contract =>
            !SymbolEqualityComparer.Default.Equals(contract.ContainingAssembly, member.ContainingAssembly)
            && contract is not IMethodSymbol { ReturnType.Name: "Task" or "ValueTask" });
    }

    private static IEnumerable<ISymbol> Contracts(ISymbol member)
    {
        for (var overridden = Overridden(member); overridden is not null; overridden = Overridden(overridden))
        {
            yield return overridden;
        }

        foreach (var contract in member.ContainingType.AllInterfaces.SelectMany(static type => type.GetMembers()))
        {
            if (SymbolEqualityComparer.Default.Equals(member.ContainingType.FindImplementationForInterfaceMember(contract), member))
            {
                yield return contract;
            }
        }
    }

    private static ISymbol? Overridden(ISymbol member) =>
        member switch
        {
            IMethodSymbol method => method.OverriddenMethod,
            IPropertySymbol property => property.OverriddenProperty,
            _ => null,
        };
}
