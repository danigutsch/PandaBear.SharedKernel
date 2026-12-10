using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>Classifies a returned task expression as one another call in the function produced, or as completed or stored.</summary>
internal static class PendingTask
{
    private const int MaximumLocalDepth = 4;

    /// <summary>
    /// Returns true when the expression is, or may be, a task that another call in this function produced: an invocation other
    /// than a completed-task factory, a local assigned from one, or a conditional, switch, or coalescing expression with such an operand.
    /// </summary>
    public static bool IsPending(ExpressionSyntax expression, SyntaxNode function, SemanticModel model, TaskTypes types, CancellationToken ct) =>
        IsPending(expression, new Scope(function, model, types, ct), 0);

    /// <summary>Returns true for <c>Task.FromResult</c>, <c>FromException</c>, <c>FromCanceled</c>, and their <c>ValueTask</c> forms.</summary>
    public static bool IsCompletedFactory(InvocationExpressionSyntax invocation, SemanticModel model, TaskTypes types, CancellationToken ct) =>
        model.GetSymbolInfo(invocation, ct).Symbol is IMethodSymbol { IsStatic: true, Name: "FromResult" or "FromException" or "FromCanceled" } method
        && types.IsFactoryType(method.ContainingType);

    /// <summary>
    /// Returns true for a call to a method, not a delegate, whose declared return type is a type parameter, such as
    /// <c>Value&lt;Task&lt;int&gt;&gt;()</c> or <c>Interlocked.Exchange(ref task, null)</c>: the task is a value the method hands
    /// over, not the result of work the callee started.
    /// </summary>
    public static bool ReturnsGenericValue(InvocationExpressionSyntax invocation, SemanticModel model, CancellationToken ct) =>
        model.GetSymbolInfo(invocation, ct).Symbol is IMethodSymbol { MethodKind: not MethodKind.DelegateInvoke } method
        && method.OriginalDefinition.ReturnType is ITypeParameterSymbol;

    /// <summary>Removes parentheses and null-forgiving operators around an expression.</summary>
    public static ExpressionSyntax Unwrap(ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    break;
                case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed:
                    expression = suppressed.Operand;
                    break;
                default:
                    return expression;
            }
        }
    }

    /// <summary>Returns the task argument of <c>new ValueTask(task)</c> or <c>new ValueTask&lt;T&gt;(task)</c>, or null for any other expression.</summary>
    public static ExpressionSyntax? WrappedTask(ExpressionSyntax expression, SemanticModel model, TaskTypes types, CancellationToken ct) =>
        expression is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments }
        && types.IsValueTask(model.GetTypeInfo(expression, ct).Type)
        && types.IsReferenceTask(model.GetTypeInfo(arguments[0].Expression, ct).Type)
            ? arguments[0].Expression
            : null;

    private static bool IsPending(ExpressionSyntax expression, Scope scope, int depth) => Unwrap(expression) switch
    {
        ConditionalExpressionSyntax conditional => IsPending(conditional.WhenTrue, scope, depth) || IsPending(conditional.WhenFalse, scope, depth),
        SwitchExpressionSyntax @switch => @switch.Arms.Any(arm => IsPending(arm.Expression, scope, depth)),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce => IsPending(coalesce.Left, scope, depth) || IsPending(coalesce.Right, scope, depth),
        CastExpressionSyntax cast => IsPending(cast.Expression, scope, depth),
        InvocationExpressionSyntax invocation => !IsCompletedFactory(invocation, scope.Model, scope.Types, scope.CancellationToken)
            && !ReturnsGenericValue(invocation, scope.Model, scope.CancellationToken),
        ConditionalAccessExpressionSyntax access => access.WhenNotNull is InvocationExpressionSyntax,
        BaseObjectCreationExpressionSyntax creation => WrappedTask(creation, scope.Model, scope.Types, scope.CancellationToken) is { } task && IsPending(task, scope, depth),
        IdentifierNameSyntax identifier => IsPendingLocal(identifier, scope, depth),
        _ => false,
    };

    private static bool IsPendingLocal(IdentifierNameSyntax identifier, Scope scope, int depth)
    {
        if (depth >= MaximumLocalDepth || scope.Model.GetSymbolInfo(identifier, scope.CancellationToken).Symbol is not ILocalSymbol local)
        {
            return false;
        }

        var initializers = local.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax(scope.CancellationToken))
            .OfType<VariableDeclaratorSyntax>()
            .Select(static declarator => declarator.Initializer?.Value)
            .OfType<ExpressionSyntax>();
        var assigned = scope.Function.DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .Where(assignment => assignment.Left is IdentifierNameSyntax target
                && target.Identifier.ValueText == local.Name
                && SymbolEqualityComparer.Default.Equals(scope.Model.GetSymbolInfo(target, scope.CancellationToken).Symbol, local))
            .Select(static assignment => assignment.Right);
        return initializers.Concat(assigned).Any(value => IsPending(value, scope, depth + 1));
    }

    private readonly struct Scope(SyntaxNode function, SemanticModel model, TaskTypes types, CancellationToken ct)
    {
        public SyntaxNode Function { get; } = function;

        public SemanticModel Model { get; } = model;

        public TaskTypes Types { get; } = types;

        public CancellationToken CancellationToken { get; } = ct;
    }
}
