using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Adds <c>using</c> directives as text changes.</summary>
internal static class NamespaceImport
{
    /// <summary>
    /// Returns the insertion of a <c>using</c> directive before the first plain directive that sorts after it, with <c>System</c>
    /// namespaces first, or after the last plain directive.
    /// </summary>
    /// <param name="root">The file.</param>
    /// <param name="text">The text of the file.</param>
    /// <param name="name">The namespace to import.</param>
    internal static TextChange Add(CompilationUnitSyntax root, SourceText text, string name)
    {
        var directive = "using " + name + ";" + LineBreak(text);
        var plain = root.Usings.Where(static item => item.Alias is null && item.StaticKeyword.Span.IsEmpty && item.GlobalKeyword.Span.IsEmpty).ToArray();
        if (plain.Length == 0)
        {
            return Insert(root.GetFirstToken().SpanStart, directive + LineBreak(text));
        }

        var next = plain.FirstOrDefault(item => !IsSystem(item) && string.CompareOrdinal(item.Name?.ToString(), name) > 0);
        return Insert(next?.SpanStart ?? text.Lines.GetLineFromPosition(plain[plain.Length - 1].Span.End).EndIncludingLineBreak, directive);
    }

    private static TextChange Insert(int position, string value) => new(new TextSpan(position, 0), value);

    private static bool IsSystem(UsingDirectiveSyntax directive) =>
        directive.Name?.ToString() is { } name && (name == "System" || name.StartsWith("System.", StringComparison.Ordinal));

    private static string LineBreak(SourceText text)
    {
        var first = text.Lines[0];
        return first.EndIncludingLineBreak > first.End ? text.ToString(TextSpan.FromBounds(first.End, first.EndIncludingLineBreak)) : "\n";
    }
}
