using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Finds what an unrestored <c>#pragma warning disable</c> applies to and the text layout around it, for the SKSTYLE026 fixes.</summary>
internal static class PragmaWarningEdit
{
    /// <summary>Returns the reported directive and the codes it leaves disabled, or <see langword="null"/> when the diagnostic no longer matches.</summary>
    /// <param name="root">The root of the document.</param>
    /// <param name="span">The span of the diagnostic.</param>
    internal static (PragmaWarningDirectiveTriviaSyntax Directive, IReadOnlyList<string> Codes)? Find(SyntaxNode root, TextSpan span)
    {
        foreach (var (directive, codes) in PragmaWarningScope.Unrestored(root))
        {
            if (directive.Span == span)
            {
                return (directive, codes);
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the largest statement or member declaration that starts right after the directive, which is the code the directive
    /// was written for, or <see langword="null"/> when the directive is not followed by one.
    /// </summary>
    /// <param name="directive">The directive.</param>
    internal static SyntaxNode? Target(DirectiveTriviaSyntax directive)
    {
        var token = directive.ParentTrivia.Token;
        SyntaxNode? target = null;
        for (var node = token.Parent; node is not null && node.GetFirstToken() == token; node = node.Parent)
        {
            if (node is (StatementSyntax or MemberDeclarationSyntax) and not (BaseNamespaceDeclarationSyntax or GlobalStatementSyntax))
            {
                target = node;
            }
        }

        return target;
    }

    /// <summary>Returns the white space before the node or directive on its line, or an empty string when other text precedes it.</summary>
    /// <param name="text">The document text.</param>
    /// <param name="position">The start of the node or directive.</param>
    internal static string Indentation(SourceText text, int position)
    {
        var line = text.Lines.GetLineFromPosition(position);
        var prefix = text.ToString(TextSpan.FromBounds(line.Start, position));
        return prefix.Trim().Length == 0 ? prefix : string.Empty;
    }

    /// <summary>Returns the line break the document uses after the directive, or a line feed.</summary>
    /// <param name="directive">The directive.</param>
    internal static string LineBreak(DirectiveTriviaSyntax directive) =>
        directive.EndOfDirectiveToken.TrailingTrivia.FirstOrDefault(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)) is { } lineBreak
        && lineBreak.IsKind(SyntaxKind.EndOfLineTrivia)
            ? lineBreak.ToString()
            : "\n";

    /// <summary>Returns the span of the whole line that holds the directive, including its line break.</summary>
    /// <param name="text">The document text.</param>
    /// <param name="directive">The directive.</param>
    internal static TextSpan LineOf(SourceText text, DirectiveTriviaSyntax directive)
    {
        var line = text.Lines.GetLineFromPosition(directive.SpanStart);
        return TextSpan.FromBounds(line.Start, line.EndIncludingLineBreak);
    }
}
