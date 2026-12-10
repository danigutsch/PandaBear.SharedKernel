using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Replaces an unrestored, justified <c>#pragma warning disable</c> with <c>[SuppressMessage]</c> attributes on the member that
/// holds the code it was written for, carrying the pragma's comment over as the justification, for <c>SKSTYLE026</c>.
/// </summary>
internal static class PragmaToSuppressMessageCodeFix
{
    private const string AttributeTypeName = "SuppressMessageAttribute";
    private const string AttributeNamespace = "System.Diagnostics.CodeAnalysis";

    /// <summary>
    /// Offers the conversion when the directive names only analyzer diagnostics whose category an analyzer of the project
    /// declares, has a trailing comment that SKSTYLE025 accepts, and precedes code inside a member.
    /// </summary>
    /// <param name="context">The code fix context.</param>
    /// <param name="diagnostic">The SKSTYLE026 diagnostic.</param>
    internal static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        var document = context.Document;
        var root = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null
            || model is null
            || PragmaWarningEdit.Find(root, diagnostic.Location.SourceSpan) is not ({ } directive, { } codes)
            || !PragmaWarningScope.Codes(directive).SequenceEqual(codes, StringComparer.OrdinalIgnoreCase)
            || codes.Any(static code => code == PragmaWarningScope.AllWarnings || code.StartsWith("CS", StringComparison.OrdinalIgnoreCase))
            || Justification(document, directive) is not { } justification
            || PragmaWarningEdit.Target(directive) is not { } target
            || Member(target) is not { } member
            || Categories(document.Project, codes) is not { } categories)
        {
            return;
        }

        var text = await document.GetTextAsync(context.CancellationToken).ConfigureAwait(false);
        var first = member.GetFirstToken();
        var name = model.LookupNamespacesAndTypes(first.SpanStart, name: AttributeTypeName)
            .Any(static symbol => symbol.ContainingNamespace?.ToDisplayString() == AttributeNamespace)
            ? "SuppressMessage"
            : AttributeNamespace + ".SuppressMessage";
        var literal = SymbolDisplay.FormatLiteral(justification, quote: true);
        var indentation = PragmaWarningEdit.Indentation(text, first.SpanStart);
        var lineBreak = PragmaWarningEdit.LineBreak(directive);
        var attributes = string.Concat(codes.Select((code, index) =>
            $"[{name}({SymbolDisplay.FormatLiteral(categories[index], quote: true)}, {SymbolDisplay.FormatLiteral(code, quote: true)}, Justification = {literal})]{lineBreak}{indentation}"));
        var updated = document.WithText(text.WithChanges(
            new TextChange(new TextSpan(first.SpanStart, 0), attributes),
            new TextChange(PragmaWarningEdit.LineOf(text, directive), string.Empty)));
        context.RegisterCodeFix(
            CodeAction.Create(
                "Replace the pragma with [SuppressMessage] on the member",
                _ => Task.FromResult(updated),
                equivalenceKey: StyleDiagnosticIds.UnrestoredPragma + ".SuppressMessage"),
            diagnostic);
    }

    private static string? Justification(Document document, PragmaWarningDirectiveTriviaSyntax directive)
    {
        var comment = directive.DescendantTrivia()
            .Where(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia))
            .Select(JustificationPolicy.CommentText)
            .FirstOrDefault();
        var policy = JustificationPolicy.For(document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider, directive.SyntaxTree);
        return policy.Reject(comment) is null ? comment : null;
    }

    // A suppression attribute is honored on types and their members, not on namespaces, top-level statements, or local functions.
    private static MemberDeclarationSyntax? Member(SyntaxNode target) =>
        target.AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .FirstOrDefault(static member => member is not (BaseNamespaceDeclarationSyntax or GlobalStatementSyntax));

    // SuppressMessage requires a category; the analyzers loaded for the project declare it for each diagnostic they report.
    private static string[]? Categories(Project project, IReadOnlyList<string> codes)
    {
        var categories = project.AnalyzerReferences
            .SelectMany(static reference => reference.GetAnalyzers(LanguageNames.CSharp))
            .SelectMany(static analyzer => analyzer.SupportedDiagnostics)
            .GroupBy(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First().Category, StringComparer.OrdinalIgnoreCase);
        var result = new string[codes.Count];
        for (var index = 0; index < codes.Count; index++)
        {
            if (!categories.TryGetValue(codes[index], out var category))
            {
                return null;
            }

            result[index] = category;
        }

        return result;
    }
}
