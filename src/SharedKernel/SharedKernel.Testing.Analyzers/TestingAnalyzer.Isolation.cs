using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Analyzers;

public sealed partial class TestingAnalyzer
{
    private static readonly DiagnosticDescriptor SutConstructionRule = new(
        TestingDiagnosticIds.SutConstructionInAct,
        "Construct the system under test in Arrange",
        "Construct '{0}' in Arrange before observing its behavior in Act",
        TestingCategory, DiagnosticSeverity.Warning, true,
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest016");

    private static void AnalyzeSutConstruction(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax method)
    {
        var markers = GetArrangeActAssertMarkers(method);
        if (!HasSingleCompleteArrangeActAssertMarkerSet(markers) || !HasOrderedArrangeActAssertMarkers(markers))
        {
            return;
        }

        var comments = method.DescendantTrivia().Where(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)).ToArray();
        var start = comments.First(static trivia => trivia.ToString().Substring(2).Trim() == ActMarker).Span.End;
        var end = comments.First(static trivia => trivia.ToString().Substring(2).Trim() == AssertMarker).SpanStart;
        foreach (var node in method.DescendantNodes(static node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax))
        {
            if (node is not BaseObjectCreationExpressionSyntax creation || node.SpanStart < start || node.Span.End > end)
            {
                continue;
            }

            var name = creation.Parent switch
            {
                EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } => variable.Identifier.ValueText,
                AssignmentExpressionSyntax { Left: IdentifierNameSyntax identifier } => identifier.Identifier.ValueText,
                _ => null,
            };
            if (name is "sut" or "systemUnderTest")
            {
                context.ReportDiagnostic(Diagnostic.Create(SutConstructionRule, creation.GetLocation(), name));
            }
        }
    }
}
