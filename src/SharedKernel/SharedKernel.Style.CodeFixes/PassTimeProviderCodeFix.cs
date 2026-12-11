using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Passes the one <c>TimeProvider</c> in scope to a <c>Task.Delay</c> call, for SKSTYLE028. A millisecond count becomes
/// <c>TimeSpan.FromMilliseconds</c>, because only the <c>TimeSpan</c> overloads take a provider.
/// </summary>
internal static class PassTimeProviderCodeFix
{
    public static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null
            || root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not InvocationExpressionSyntax invocation
            || model.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol { Name: "Delay", Parameters.Length: > 0 } method
            || method.ContainingType.ToDisplayString() != "System.Threading.Tasks.Task"
            || invocation.ArgumentList.Arguments.Any(static argument => argument.NameColon is not null)
            || TimeProviderInScope.Find(model, invocation.SpanStart) is not { } provider)
        {
            return;
        }

        var arguments = invocation.ArgumentList.Arguments;
        var duration = method.Parameters[0].Type.SpecialType == SpecialType.System_Int32
            ? FromMilliseconds(model, invocation.SpanStart, arguments[0].Expression)
            : arguments[0].Expression;
        var replacement = invocation.WithArgumentList(SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(
            [SyntaxFactory.Argument(duration), SyntaxFactory.Argument(provider), .. arguments.Skip(1)])))
            .WithAdditionalAnnotations(Formatter.Annotation);
        var updated = context.Document.WithSyntaxRoot(root.ReplaceNode(invocation, replacement));
        var compilation = await updated.Project.GetCompilationAsync(context.CancellationToken).ConfigureAwait(false);
        if (compilation is null || compilation.GetDiagnostics(context.CancellationToken).Any(static d => d.Severity == DiagnosticSeverity.Error))
        {
            return;
        }

        context.RegisterCodeFix(CodeAction.Create("Pass the in-scope TimeProvider", _ => Task.FromResult(updated), "PassTimeProvider"), diagnostic);
    }

    // TimeSpan is written short where it binds to System.TimeSpan, and fully qualified where a using or a member hides it.
    private static InvocationExpressionSyntax FromMilliseconds(SemanticModel model, int position, ExpressionSyntax milliseconds)
    {
        var shortName = SyntaxFactory.ParseTypeName("TimeSpan");
        var type = model.GetSpeculativeTypeInfo(position, shortName, SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
        var name = type?.ToDisplayString() == "System.TimeSpan" ? "TimeSpan" : "global::System.TimeSpan";
        return SyntaxFactory.InvocationExpression(
            SyntaxFactory.ParseExpression(name + ".FromMilliseconds"),
            SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(milliseconds.WithoutTrivia()))));
    }
}
