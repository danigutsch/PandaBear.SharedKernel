using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Recognizes a stream override of the array-based <c>ReadAsync</c> or <c>WriteAsync</c> that passes the call on to the same
/// overload of another stream. Awaiting that call raises CA1835, and the Memory overload that CA1835 asks for runs a different
/// method of the inner stream than the caller chose, so the override returns the inner task as it is.
/// </summary>
internal static class StreamPassThrough
{
    /// <summary>Returns true when the function overrides an array-based stream overload and every returned expression calls that overload.</summary>
    public static bool Forwards(IMethodSymbol function, IEnumerable<ExpressionSyntax> returned, SemanticModel model, CancellationToken ct)
    {
        if (!function.IsOverride || ArrayOverload(function) is not { } overload)
        {
            return false;
        }

        return returned.All(expression => PendingTask.Unwrap(expression) is InvocationExpressionSyntax invocation
            && model.GetSymbolInfo(invocation, ct).Symbol is IMethodSymbol called
            && SymbolEqualityComparer.Default.Equals(ArrayOverload(called), overload));
    }

    private static IMethodSymbol? ArrayOverload(IMethodSymbol method)
    {
        var root = method;
        while (root.OverriddenMethod is { } overridden)
        {
            root = overridden;
        }

        return root is
        {
            Name: "ReadAsync" or "WriteAsync",
            ContainingType: { Name: "Stream", ContainingNamespace: { Name: "IO", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } },
        }
            && root.Parameters.Length > 0
            && root.Parameters[0].Type is IArrayTypeSymbol
            ? root
            : null;
    }
}
