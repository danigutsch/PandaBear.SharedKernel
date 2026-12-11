using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports an <c>Assert.Skip</c>, <c>Assert.SkipWhen</c>, or <c>Assert.SkipUnless</c> call that skips on every run, for SKTEST025.</summary>
internal static class AssertSkipAnalysis
{
    /// <summary>Registers the assertion analysis when the compilation references <c>Xunit.Assert</c>.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Register(CompilationStartAnalysisContext context)
    {
        if (context.Compilation.GetTypeByMetadataName("Xunit.Assert") is { } assert)
        {
            context.RegisterOperationAction(
                operationContext => Analyze(operationContext, assert),
                OperationKind.Invocation);
        }
    }

    private static void Analyze(OperationAnalysisContext context, INamedTypeSymbol assert)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, assert))
        {
            return;
        }

        var unconditional = method.Name switch
        {
            UnconditionalSkipAnalysis.SkipProperty => IsStraightLineTestStatement(invocation, context),
            UnconditionalSkipAnalysis.SkipWhenProperty => HasConstantCondition(invocation, expected: true),
            UnconditionalSkipAnalysis.SkipUnlessProperty => HasConstantCondition(invocation, expected: false),
            _ => false,
        };
        if (unconditional)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnconditionalSkipAnalysis.Rule,
                invocation.Syntax.GetLocation(),
                $"Assert.{method.Name}",
                "Assert.SkipUnless or Assert.SkipWhen and a real condition"));
        }
    }

    private static bool HasConstantCondition(IInvocationOperation invocation, bool expected) =>
        invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal == 0)?.Value.ConstantValue is { HasValue: true, Value: bool value }
        && value == expected;

    // Assert.Skip runs on every execution when it is a statement of the test body itself and no earlier statement can leave the
    // test first; inside an if, a loop, a switch, a try, or a helper, a condition decides whether it runs.
    private static bool IsStraightLineTestStatement(IInvocationOperation invocation, OperationAnalysisContext context)
    {
        if (invocation.Syntax.Parent is not { } parent
            || context.ContainingSymbol is not IMethodSymbol method
            || !XunitTestMethods.IsTest(method))
        {
            return false;
        }

        if (parent is ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax })
        {
            return true;
        }

        return parent is ExpressionStatementSyntax { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } body } statement
            && !body.Statements.TakeWhile(candidate => candidate != statement).Any(LeavesEarly);
    }

    private static bool LeavesEarly(StatementSyntax statement) =>
        statement.DescendantNodesAndSelf(static node => node is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or LocalFunctionStatementSyntax))
            .Any(static node => node is ReturnStatementSyntax or GotoStatementSyntax || node.IsKind(SyntaxKind.YieldBreakStatement));
}
