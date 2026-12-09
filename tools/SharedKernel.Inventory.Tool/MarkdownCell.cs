using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Escapes declared text for a markdown table cell or link text, so that it cannot end its cell, open markup or inject markup of its own.</summary>
internal static class MarkdownCell
{
    /// <summary>Escapes the characters that carry markup inside a cell.</summary>
    /// <param name="text">One line of declared text.</param>
    /// <returns>The text with <c>\ | ` [ ]</c> escaped and <c>&lt; &gt;</c> written as entities.</returns>
    internal static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '<':
                    builder.Append("&lt;");
                    break;
                case '>':
                    builder.Append("&gt;");
                    break;
                case '\\' or '|' or '`' or '[' or ']':
                    builder.Append('\\').Append(ch);
                    break;
                default:
                    builder.Append(ch);
                    break;
            }
        }

        return builder.ToString();
    }
}
