using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the <c>as</c> part of a template: literals stay as they are and <c>{field}</c> or <c>{field|upper}</c> takes the value from the scope.</summary>
internal static class TemplateValue
{
    private const int MaxText = 4096;

    /// <summary>Renders a node. A scalar that is exactly one placeholder keeps the placeholder's type, so a list stays a list.</summary>
    /// <exception cref="FormatException">The node uses a tag, a placeholder is malformed or unknown, or the result is too large.</exception>
    internal static object? Render(YamlValue node, TemplateScope scope)
    {
        if (node.Tag is not null || node.Anchor is not null || node.Kind == YamlValueKind.Alias)
        {
            throw new FormatException("A template value cannot be tagged, anchored or an alias.");
        }

        return node.Kind switch
        {
            YamlValueKind.Sequence => node.Items.Select(item => Render(item, scope)).ToList(),
            YamlValueKind.Mapping when TemplateEach.Is(node) => TemplateEach.Evaluate(node.Entries[0].Value, scope),
            YamlValueKind.Mapping => RenderMapping(node, scope),
            _ => node.Text.Contains('{', StringComparison.Ordinal) || node.Text.Contains('}', StringComparison.Ordinal) ? Interpolate(node.Text, scope) : TemplateData.From(node),
        };
    }

    private static Dictionary<string, object?> RenderMapping(YamlValue node, TemplateScope scope)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || key.Text.Length == 0 || !result.TryAdd(key.Text, Render(value, scope)))
            {
                throw new FormatException("A template mapping needs unique text keys.");
            }
        }

        return result;
    }

    private static object? Interpolate(string text, TemplateScope scope)
    {
        if (text.Length > 2 && text[0] == '{' && text[^1] == '}' && text.IndexOfAny(['{', '}'], 1, text.Length - 2) < 0)
        {
            return Reference(text[1..^1], scope, text: false);
        }

        var result = new StringBuilder();
        for (var index = 0; index < text.Length; index++)
        {
            index = Append(result, text, index, scope);
        }

        return result.Length > MaxText ? throw new FormatException("A template text is too long.") : result.ToString();
    }

    /// <summary>Appends the literal character or placeholder at <paramref name="index"/> and returns the index of its last character.</summary>
    private static int Append(StringBuilder result, string text, int index, TemplateScope scope)
    {
        var current = text[index];
        if (current is '{' or '}' && index + 1 < text.Length && text[index + 1] == current)
        {
            result.Append(current);
            return index + 1;
        }

        if (current == '}')
        {
            throw new FormatException("A closing brace needs to be doubled.");
        }

        if (current != '{')
        {
            result.Append(current);
            return index;
        }

        var length = text.AsSpan(index + 1).IndexOf('}');
        if (length < 0)
        {
            throw new FormatException("A placeholder is not closed.");
        }

        var end = index + 1 + length;
        result.Append((string)Reference(text[(index + 1)..end], scope, text: true)!);
        return end;
    }

    private static object? Reference(string body, TemplateScope scope, bool text)
    {
        var parts = body.Split('|');
        if (parts.Length > 2 || parts[0].Length == 0 || parts[0].Any(static c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')))
        {
            throw new FormatException("A placeholder is a field name with an optional |upper.");
        }

        var value = scope.Lookup(parts[0]);
        if (parts.Length == 2)
        {
            var spelled = TemplateData.Text(value);
            return parts[1] switch
            {
                "upper" => spelled.ToUpperInvariant(),
                _ => throw new FormatException("The only placeholder filter is upper."),
            };
        }

        return text ? TemplateData.Text(value) : value;
    }
}
