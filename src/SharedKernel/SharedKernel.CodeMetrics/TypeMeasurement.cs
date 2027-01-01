using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.CodeMetrics;

/// <summary>Measures a type over all its partial declarations.</summary>
/// <param name="source">The source of the project.</param>
/// <param name="owner">The type.</param>
/// <param name="parts">The declarations of the type that contain written source.</param>
internal sealed class TypeMeasurement(MeasuredSource source, INamedTypeSymbol owner, IReadOnlyList<TypeDeclarationSyntax> parts)
{
    /// <summary>Returns the report row of the type.</summary>
    /// <returns>The row.</returns>
    public JsonObject ToJson()
    {
        var dependencies = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var routines = new JsonArray();
        var state = new SharedState(owner);
        foreach (var part in parts)
        {
            var model = source.Compilation.GetSemanticModel(part.SyntaxTree);
            foreach (var routine in part.Members.OfType<BaseMethodDeclarationSyntax>().Where(source.IsWritten))
            {
                if (RoutineMeasurement.Measure(source, model, routine) is { } row)
                {
                    routines.Add((JsonNode)row);
                }
            }

            dependencies.UnionWith(source.Names(part).Select(name => Dependency(model, name)).OfType<ISymbol>());
            foreach (var method in part.Members.OfType<MethodDeclarationSyntax>().Where(source.IsWritten))
            {
                state.Add(model, method);
            }
        }

        state.FollowCalls();
        var fileLocal = IsFileLocal();
        var (visible, pairs, connected) = state.CountPairs();
        return new JsonObject
        {
            ["type"] = owner.ToDisplayString(),
            ["fileLocal"] = fileLocal,
            ["file"] = fileLocal ? source.Place(parts[0]).File : null,
            ["stateful"] = owner.GetMembers().OfType<IFieldSymbol>().Any(static field => !field.IsStatic),
            ["inheritanceDepth"] = InheritanceDepth(),
            ["directInterfaces"] = owner.Interfaces.Length,
            ["routines"] = routines,
            ["coupling"] = dependencies.Count,
            ["sharedState"] = state.ToJson(),
            ["methods"] = visible,
            ["pairs"] = pairs,
            ["connected"] = connected,
            ["cohesion"] = pairs == 0 ? null : (double)connected / pairs,
        };
    }

    private INamedTypeSymbol? Dependency(SemanticModel model, SimpleNameSyntax name)
    {
        var symbol = model.GetSymbolInfo(name).Symbol;
        var target = symbol switch
        {
            INamedTypeSymbol named => named.OriginalDefinition,
            IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType?.OriginalDefinition,
            _ => null,
        };
        return SymbolEqualityComparer.Default.Equals(target, owner) ? null : target;
    }

    private bool IsFileLocal()
    {
        for (var containing = owner; containing is not null; containing = containing.ContainingType)
        {
            if (containing.IsFileLocal)
            {
                return true;
            }
        }

        return false;
    }

    private int InheritanceDepth()
    {
        var depth = 0;
        for (var ancestor = owner.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
        {
            depth++;
        }

        return depth;
    }
}
