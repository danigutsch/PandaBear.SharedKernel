using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Finds functions that return a task produced by another call without awaiting it. The analyzer and its code fix share this
/// one definition, so a fix is offered exactly where the diagnostic is reported.
/// </summary>
internal static class ElidedAwait
{
    /// <summary>Returns true when the function is not async, can become async, and returns a task it could await.</summary>
    public static bool Elides(SyntaxNode function, SemanticModel model, TaskTypes types, CancellationToken ct)
    {
        if (AsyncFunction.GetBody(function) is null
            || AsyncFunction.GetSymbol(function, model, ct) is not { IsAsync: false } symbol
            || !types.IsAnyTask(symbol.ReturnType)
            || !AsyncFunction.CanBeAsync(symbol, function)
            || (function is AnonymousFunctionExpressionSyntax anonymous && !AsyncFunction.IsTaskDelegate(anonymous, model, ct)))
        {
            return false;
        }

        var returned = AsyncFunction.ReturnedExpressions(function).ToList();
        return returned.Exists(expression => PendingTask.IsPending(expression, function, model, types, ct))
            && !returned.Exists(expression => AsyncFunction.IsInsideAwaitFreeStatement(expression, function, model, ct))
            && !StreamPassThrough.Forwards(symbol, returned, model, ct);
    }
}
