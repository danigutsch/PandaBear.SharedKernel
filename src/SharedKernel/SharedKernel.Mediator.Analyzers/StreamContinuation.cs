using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Mediator.Analyzers;

/// <summary>Recognizes a stream behavior that hands the next stream back unchanged.</summary>
internal static class StreamContinuation
{
    /// <summary>Returns whether the continuation is all that the method calls. It takes no token, so there is nothing to pass one to.</summary>
    /// <param name="method">The method that handles the stream.</param>
    /// <param name="continuationType">The delegate type of the continuation, when the compilation has it.</param>
    internal static bool IsOnlyCallOf(IMethodSymbol method, INamedTypeSymbol? continuationType)
    {
        var continuation = method.Parameters.FirstOrDefault(parameter =>
            SymbolEqualityComparer.Default.Equals(parameter.Type.OriginalDefinition, continuationType));
        if (continuation is null)
        {
            return false;
        }

        var calls = method.DeclaringSyntaxReferences
            .SelectMany(static reference => reference.GetSyntax().DescendantNodes().OfType<InvocationExpressionSyntax>())
            .ToList();
        return calls.Count > 0 && calls.All(call => call.Expression is IdentifierNameSyntax identifier
            && string.Equals(identifier.Identifier.ValueText, continuation.Name, StringComparison.Ordinal));
    }
}
