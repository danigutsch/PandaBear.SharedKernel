using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Recognizes a delay that is the interval of a loop polling for a condition, which SKTEST026 allows.</summary>
internal static class PollLoop
{
    /// <summary>Returns whether the delay is the interval of a loop that polls for a condition.</summary>
    /// <param name="invocation">The delay invocation.</param>
    /// <remarks>A delay in the body of a loop that re-checks a condition is the interval of a poll that waits for that
    /// condition. A counted loop polls too when its body can leave early, as in a bounded number of attempts that returns once
    /// the state is there; a counted loop without an exit repeats a fixed wait and is reported. A lambda or local function
    /// between the delay and the loop runs on its own schedule, so the search stops there.</remarks>
    internal static bool IsPollInterval(IInvocationOperation invocation)
    {
        foreach (var ancestor in invocation.Syntax.Ancestors())
        {
            switch (ancestor)
            {
                case WhileStatementSyntax or DoStatementSyntax:
                    return true;
                case ForStatementSyntax loop:
                    return loop.Condition is null || ReadsOutsideState(loop, invocation.SemanticModel) || CanLeaveEarly(loop.Statement);
                case CommonForEachStatementSyntax loop:
                    return CanLeaveEarly(loop.Statement);
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax:
                    return false;
            }
        }

        return false;
    }

    // A return or throw leaves the loop; a break leaves it only when no nested loop or switch takes it first.
    private static bool CanLeaveEarly(StatementSyntax body) =>
        body.DescendantNodesAndSelf(static node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .Any(node => node is ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax
                || node is BreakStatementSyntax && !node.Ancestors().TakeWhile(ancestor => ancestor != body.Parent)
                    .Any(static ancestor => ancestor is WhileStatementSyntax or DoStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax or SwitchStatementSyntax));

    private static bool ReadsOutsideState(ForStatementSyntax loop, SemanticModel? model)
    {
        if (model is null || loop.Condition is null)
        {
            return false;
        }

        var counters = loop.Declaration?.Variables.Select(variable => model.GetDeclaredSymbol(variable)).ToArray() ?? [];
        return loop.Condition.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Select(identifier => model.GetSymbolInfo(identifier).Symbol)
            .Any(symbol => symbol is IPropertySymbol or IMethodSymbol or IParameterSymbol
                || symbol is ILocalSymbol { IsConst: false } local && !counters.Contains(local, SymbolEqualityComparer.Default)
                || symbol is IFieldSymbol { IsConst: false });
    }
}
