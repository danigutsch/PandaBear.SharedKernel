using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a member or element read directly from a parenthesized <c>await</c> (SKSTYLE035).</summary>
internal static class AwaitMemberAccessAnalysis
{
    /// <summary>The SKSTYLE035 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.AwaitMemberAccess,
        title: "Name an awaited result before using its members",
        messageFormat: "Assign the awaited result to a named variable before using its members",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "In '(await Call()).Member' the reader has to work outwards from the parentheses to learn what was awaited and what the member belongs to. A variable names the result and leaves one step on each line.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle035");

    /// <summary>Reports the await when a member or element is read from the parentheses around it.</summary>
    /// <param name="context">The syntax node analysis context.</param>
    internal static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var receiver = context.Node switch
        {
            MemberAccessExpressionSyntax member => member.Expression,
            ElementAccessExpressionSyntax element => element.Expression,
            ConditionalAccessExpressionSyntax conditional => conditional.Expression,
            _ => null,
        };

        if (receiver is not null && AwaitIn(receiver) is { } awaited)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, awaited.GetLocation()));
        }
    }

    // Parentheses, casts and '!' change nothing about what the reader has to unpick.
    private static AwaitExpressionSyntax? AwaitIn(ExpressionSyntax receiver)
    {
        var parenthesized = false;
        for (var current = receiver; ;)
        {
            switch (current)
            {
                case ParenthesizedExpressionSyntax parentheses:
                    parenthesized = true;
                    current = parentheses.Expression;
                    break;
                case CastExpressionSyntax cast:
                    current = cast.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    current = postfix.Operand;
                    break;
                default:
                    return parenthesized ? current as AwaitExpressionSyntax : null;
            }
        }
    }
}
