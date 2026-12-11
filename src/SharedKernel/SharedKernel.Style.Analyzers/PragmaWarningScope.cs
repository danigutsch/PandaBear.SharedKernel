using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Follows the <c>#pragma warning</c> directives of a file in order and finds each <c>disable</c> whose warnings no later
/// <c>restore</c> turns back on, for SKSTYLE026 and its code fixes.
/// </summary>
internal static class PragmaWarningScope
{
    /// <summary>The key under which every warning of a <c>disable</c> without codes is tracked.</summary>
    internal const string AllWarnings = "*";

    /// <summary>Returns the <c>disable</c> directives inside the file's code with the warning codes that stay disabled to the end of the file.</summary>
    /// <param name="root">The root of the file.</param>
    /// <remarks>
    /// A <c>disable</c> before the first namespace, type, or statement of the file is a deliberate whole-file scope and is not
    /// returned. A <c>disable</c> without codes is returned with <see cref="AllWarnings"/> while no <c>restore</c> without codes follows.
    /// </remarks>
    internal static ImmutableArray<(PragmaWarningDirectiveTriviaSyntax Directive, ImmutableArray<string> Codes)> Unrestored(SyntaxNode root)
    {
        if (!root.ContainsDirectives)
        {
            return [];
        }

        var open = new Dictionary<string, List<PragmaWarningDirectiveTriviaSyntax>>(StringComparer.OrdinalIgnoreCase);
        for (var directive = root.GetFirstDirective(); directive is not null; directive = directive.GetNextDirective())
        {
            if (directive is PragmaWarningDirectiveTriviaSyntax pragma)
            {
                Apply(open, pragma);
            }
        }

        var codeStart = CodeStart(root);
        return [.. open
            .SelectMany(static entry => entry.Value.Select(directive => (Directive: directive, Code: entry.Key)))
            .Where(item => item.Directive.SpanStart > codeStart)
            .GroupBy(static item => item.Directive)
            .OrderBy(static group => group.Key.SpanStart)
            .Select(group => (group.Key, group.Select(static item => item.Code).OrderBy(code => Order(group.Key, code)).ToImmutableArray()))];
    }

    // Opens each code a disable names, or every warning when it names none; a restore closes the codes it names, or all of them.
    private static void Apply(Dictionary<string, List<PragmaWarningDirectiveTriviaSyntax>> open, PragmaWarningDirectiveTriviaSyntax pragma)
    {
        var codes = Codes(pragma);
        if (pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword))
        {
            Open(open, pragma, codes.IsEmpty ? [AllWarnings] : codes);
        }
        else if (codes.IsEmpty)
        {
            open.Clear();
        }
        else
        {
            foreach (var code in codes)
            {
                _ = open.Remove(code);
            }
        }
    }

    private static void Open(Dictionary<string, List<PragmaWarningDirectiveTriviaSyntax>> open, PragmaWarningDirectiveTriviaSyntax pragma, ImmutableArray<string> codes)
    {
        foreach (var code in codes)
        {
            if (!open.TryGetValue(code, out var directives))
            {
                open[code] = directives = [];
            }

            directives.Add(pragma);
        }
    }

    /// <summary>Returns the warning codes a directive names, with a bare number written as the compiler warning <c>CS</c> code.</summary>
    /// <param name="pragma">The directive.</param>
    internal static ImmutableArray<string> Codes(PragmaWarningDirectiveTriviaSyntax pragma) =>
        [.. pragma.ErrorCodes.Select(static code => code switch
        {
            LiteralExpressionSyntax { Token.Value: int number } => "CS" + number.ToString("D4", CultureInfo.InvariantCulture),
            _ => code.ToString().Trim(),
        })];

    private static int CodeStart(SyntaxNode root) => root is CompilationUnitSyntax { Members: { Count: > 0 } members }
        ? members[0].SpanStart
        : root.FullSpan.End;

    private static int Order(PragmaWarningDirectiveTriviaSyntax directive, string code)
    {
        var index = Codes(directive).ToList().FindIndex(candidate => string.Equals(candidate, code, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }
}
