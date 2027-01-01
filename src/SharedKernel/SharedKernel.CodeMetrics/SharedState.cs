using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.CodeMetrics;

/// <summary>The instance fields and properties that the instance methods of a type use, which its cohesion follows from.</summary>
/// <param name="owner">The type.</param>
internal sealed class SharedState(INamedTypeSymbol owner)
{
    private readonly Dictionary<IMethodSymbol, HashSet<ISymbol>> _members = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<IMethodSymbol, List<IMethodSymbol>> _calls = new(SymbolEqualityComparer.Default);

    /// <summary>Adds what a method uses, together with the local functions that it invokes.</summary>
    /// <param name="model">The semantic model of the file.</param>
    /// <param name="declaration">The declaration of the method. A static method and a partial definition add nothing.</param>
    public void Add(SemanticModel model, MethodDeclarationSyntax declaration)
    {
        if (model.GetDeclaredSymbol(declaration) is not { IsStatic: false, IsPartialDefinition: false } method)
        {
            return;
        }

        var logicalMethod = method.PartialDefinitionPart ?? method;
        _members[logicalMethod] = new(SymbolEqualityComparer.Default);
        _calls[logicalMethod] = [];
        var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var pending = new Queue<SyntaxNode>([declaration]);
        while (pending.TryDequeue(out var scope))
        {
            var used = scope.DescendantNodes(node => node == scope || node is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
                .Where(static node => node is InvocationExpressionSyntax or SimpleNameSyntax)
                .Select(node => (IsCall: node is InvocationExpressionSyntax, model.GetSymbolInfo(node).Symbol));
            foreach (var (isCall, symbol) in used)
            {
                if (isCall && LocalFunction(symbol) is { } local)
                {
                    if (visited.Add(symbol!.OriginalDefinition))
                    {
                        pending.Enqueue(local);
                    }
                }
                else
                {
                    AddUse(logicalMethod, isCall, symbol);
                }
            }
        }
    }

    /// <summary>Gives each method the members that the methods it calls use, directly or through further calls.</summary>
    public void FollowCalls()
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var (method, called) in _calls)
            {
                var members = _members[method];
                var before = members.Count;
                foreach (var helper in called)
                {
                    members.UnionWith(_members.GetValueOrDefault(helper) ?? []);
                }

                changed |= before != members.Count;
            }
        }
        while (changed);
    }

    /// <summary>Counts the methods that other types can call, their pairs, and the pairs that share a member.</summary>
    /// <returns>The counts.</returns>
    public (int Methods, long Pairs, long Connected) CountPairs()
    {
        var visible = _members
            .Where(static entry => entry.Key.DeclaredAccessibility != Accessibility.Private || entry.Key.ExplicitInterfaceImplementations.Length > 0)
            .Select(static entry => entry.Value).ToArray();
        var connected = visible.Index().Sum(entry => visible.Take(entry.Index).LongCount(entry.Item.Overlaps));
        return (visible.Length, (long)visible.Length * (visible.Length - 1) / 2, connected);
    }

    /// <summary>Returns the members that each method uses.</summary>
    /// <returns>A row for each method.</returns>
    public JsonArray ToJson() => new([.. _members.OrderBy(static entry => entry.Key.ToDisplayString(), StringComparer.Ordinal).Select(static entry => new JsonObject
    {
        ["method"] = RoutineName.Of(entry.Key),
        ["members"] = new JsonArray([.. entry.Value.Select(static member => member.Name).Order(StringComparer.Ordinal).Select(static name => JsonValue.Create(name))]),
    })]);

    private static SyntaxNode? LocalFunction(ISymbol? called) =>
        called is IMethodSymbol { MethodKind: MethodKind.LocalFunction } ? called.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() : null;

    private void AddUse(IMethodSymbol user, bool isCall, ISymbol? symbol)
    {
        if (symbol is not { IsStatic: false } || !IsOwn(symbol))
        {
            return;
        }

        if (isCall && symbol is IMethodSymbol called)
        {
            _calls[user].Add((called.PartialDefinitionPart ?? called).OriginalDefinition);
        }
        else if (!isCall && symbol is (IFieldSymbol or IPropertySymbol))
        {
            _members[user].Add(symbol.OriginalDefinition);
        }
    }

    private bool IsOwn(ISymbol member) => SymbolEqualityComparer.Default.Equals(member.ContainingType, owner);
}
