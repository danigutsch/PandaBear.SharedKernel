using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Rewrites the task expressions a function returns into what the same function returns once it is async.</summary>
/// <param name="model">The semantic model of the unchanged document.</param>
/// <param name="types">The task types of the compilation.</param>
/// <param name="returnType">The task type the function returns.</param>
/// <param name="configureAwait">Whether each added await calls <c>ConfigureAwait(false)</c>.</param>
/// <param name="ct">Cancels semantic queries.</param>
internal sealed class AwaitedExpression(SemanticModel model, TaskTypes types, ITypeSymbol returnType, bool configureAwait, CancellationToken ct)
{
    /// <summary>Gets a value indicating whether an expression was met that has no safe rewrite, such as a null task.</summary>
    public bool Failed { get; private set; }

    private readonly bool _valueTask = types.IsValueTask(returnType);

    /// <summary>Gets a value indicating whether the function returns <c>Task&lt;T&gt;</c> or <c>ValueTask&lt;T&gt;</c>.</summary>
    public bool HasResult { get; } = types.HasResult(returnType);

    /// <summary>Returns <c>await expression</c>, awaiting the wrapped task of <c>new ValueTask(task)</c> directly.</summary>
    public ExpressionSyntax Await(ExpressionSyntax expression)
    {
        var core = PendingTask.Unwrap(expression);
        var leaves = TaskExpression.Leaves(core).ToList();
        Failed |= (leaves.Count > 1 && _valueTask)
            || leaves.Exists(leaf => IsNullTask(leaf) || (leaf is ImplicitObjectCreationExpressionSyntax && (leaf != core || PendingTask.WrappedTask(leaf, model, types, ct) is null)));
        return AwaitSyntax.Create((PendingTask.WrappedTask(core, model, types, ct) ?? core).WithoutTrivia(), configureAwait).WithTriviaFrom(expression);
    }

    /// <summary>
    /// Returns the value an async function returns in place of a returned <c>Task&lt;T&gt;</c>: the value of a completed task, the
    /// awaited task, or a conditional or switch expression rewritten branch by branch. A <c>Task&lt;T&gt;</c> expression is rewritten
    /// branch by branch only when a branch is a completed task or throws; a <c>ValueTask&lt;T&gt;</c> expression always is, because
    /// CA2012 requires each <c>ValueTask</c> to be awaited directly.
    /// </summary>
    public ExpressionSyntax Value(ExpressionSyntax expression) => Value(expression, isBranch: false);

    private ExpressionSyntax Value(ExpressionSyntax expression, bool isBranch) => PendingTask.Unwrap(expression) switch
    {
        ConditionalExpressionSyntax conditional when _valueTask || IsSimple(conditional.WhenTrue) || IsSimple(conditional.WhenFalse) =>
            conditional.WithWhenTrue(Branch(conditional.WhenTrue)).WithWhenFalse(Branch(conditional.WhenFalse)).WithTriviaFrom(expression),
        SwitchExpressionSyntax @switch when _valueTask || @switch.Arms.Any(arm => IsSimple(arm.Expression)) =>
            @switch.WithArms(SyntaxFactory.SeparatedList(
                @switch.Arms.Select(arm => arm.WithExpression(Value(arm.Expression, isBranch: true))),
                @switch.Arms.GetSeparators())).WithTriviaFrom(expression),
        ThrowExpressionSyntax => expression,
        var core => CompletedValue(core) is { } value && !(isBranch && IsBoolean(value))
            ? value.WithTriviaFrom(expression)
            : Await(expression),
    };

    /// <summary>Returns true for a completed task without a result, which an async function replaces with a plain return.</summary>
    public bool IsCompletedWithoutResult(ExpressionSyntax expression) => PendingTask.Unwrap(expression) switch
    {
        MemberAccessExpressionSyntax or IdentifierNameSyntax =>
            model.GetSymbolInfo(PendingTask.Unwrap(expression), ct).Symbol is IPropertySymbol { Name: "CompletedTask", IsStatic: true } property
            && types.IsFactoryType(property.ContainingType),
        BaseObjectCreationExpressionSyntax creation => creation.ArgumentList is null or { Arguments.Count: 0 } && types.IsValueTask(model.GetTypeInfo(creation, ct).Type),
        var core => TaskExpression.IsDefault(core) && types.IsValueTask(returnType),
    };

    private ExpressionSyntax Branch(ExpressionSyntax branch)
    {
        var value = Value(branch, isBranch: true);
        return value is ConditionalExpressionSyntax or AnonymousFunctionExpressionSyntax or AssignmentExpressionSyntax
            ? SyntaxFactory.ParenthesizedExpression(value.WithoutTrivia()).WithTriviaFrom(value)
            : value;
    }

    private bool IsSimple(ExpressionSyntax expression) =>
        PendingTask.Unwrap(expression) is var core
        && (core is ThrowExpressionSyntax || (!IsNullTask(core) && CompletedValue(core) is { } value && !IsBoolean(value)));

    /// <summary>A boolean literal branch would make the conditional simplifiable (IDE0075), so its completed task stays awaited.</summary>
    private static bool IsBoolean(ExpressionSyntax value) =>
        value.IsKind(SyntaxKind.TrueLiteralExpression) || value.IsKind(SyntaxKind.FalseLiteralExpression);

    private ExpressionSyntax? CompletedValue(ExpressionSyntax core) => core switch
    {
        InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments } invocation
            when PendingTask.IsCompletedFactory(invocation, model, types, ct) && Name(invocation) == "FromResult" => arguments[0].Expression.WithoutTrivia(),
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments } creation
            when model.GetSymbolInfo(creation, ct).Symbol is IMethodSymbol constructor
                && types.IsValueTask(constructor.ContainingType)
                && constructor.OriginalDefinition.Parameters[0].Type.TypeKind == TypeKind.TypeParameter => arguments[0].Expression.WithoutTrivia(),
        _ when TaskExpression.IsDefault(core) && types.IsValueTask(returnType) => SyntaxFactory.LiteralExpression(SyntaxKind.DefaultLiteralExpression),
        _ => null,
    };

    private string? Name(InvocationExpressionSyntax invocation) => model.GetSymbolInfo(invocation, ct).Symbol?.Name;

    private bool IsNullTask(ExpressionSyntax core) =>
        core.IsKind(SyntaxKind.NullLiteralExpression) || (TaskExpression.IsDefault(core) && !types.IsValueTask(returnType));
}
