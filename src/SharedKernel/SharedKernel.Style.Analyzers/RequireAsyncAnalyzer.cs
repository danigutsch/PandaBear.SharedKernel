using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports functions that return a task from another call instead of awaiting it in an async function.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RequireAsyncAnalyzer : DiagnosticAnalyzer
{
    private const string ExpressionLambdasKey = "sharedkernel_style_require_async_expression_lambdas";

    private static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.ElidedAwait,
        title: "Await the returned task in an async function",
        messageFormat: "{0} returns a task from another call without awaiting it; declare it async and await the task",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A function that returns another call's task without awaiting it is missing from exception stack traces, throws synchronously instead of through the returned task, and leaves its using and try scopes before the task completes.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle021");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(static start =>
        {
            var types = new TaskTypes(start.Compilation);
            start.RegisterSyntaxNodeAction(
                node => Analyze(node, types),
                SyntaxKind.MethodDeclaration,
                SyntaxKind.LocalFunctionStatement,
                SyntaxKind.SimpleLambdaExpression,
                SyntaxKind.ParenthesizedLambdaExpression,
                SyntaxKind.AnonymousMethodExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, TaskTypes types)
    {
        if (context.Node is LambdaExpressionSyntax { ExpressionBody: not null } && !IncludesExpressionLambdas(context))
        {
            return;
        }

        if (ElidedAwait.Elides(context.Node, context.SemanticModel, types, context.CancellationToken)
            && Function(context) is var function
            && !BenchmarkCode.Contains(function)
            && !RuleExemptions.Exempts(function, StyleDiagnosticIds.ElidedAwait))
        {
            var (location, name) = Describe(context.Node);
            context.ReportWrittenCode(Diagnostic.Create(Rule, location, name));
        }
    }

    // A method or local function declares its symbol; a lambda or anonymous method binds to one whose container is the member.
    private static ISymbol? Function(SyntaxNodeAnalysisContext context) =>
        context.Node is MethodDeclarationSyntax or LocalFunctionStatementSyntax
            ? context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken)
            : context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol;

    private static bool IncludesExpressionLambdas(SyntaxNodeAnalysisContext context)
    {
        var provider = context.Options.AnalyzerConfigOptionsProvider;
        return (provider.GetOptions(context.Node.SyntaxTree).TryGetValue(ExpressionLambdasKey, out var value)
                || provider.GlobalOptions.TryGetValue(ExpressionLambdasKey, out value))
            && bool.TryParse(value, out var included)
            && included;
    }

    private static (Location Location, string Name) Describe(SyntaxNode function) => function switch
    {
        MethodDeclarationSyntax method => (method.Identifier.GetLocation(), $"Method '{method.Identifier.ValueText}'"),
        LocalFunctionStatementSyntax local => (local.Identifier.GetLocation(), $"Local function '{local.Identifier.ValueText}'"),
        LambdaExpressionSyntax lambda => (lambda.ArrowToken.GetLocation(), "The lambda"),
        AnonymousMethodExpressionSyntax anonymous => (anonymous.DelegateKeyword.GetLocation(), "The anonymous method"),
        _ => (function.GetLocation(), "The function"),
    };
}
