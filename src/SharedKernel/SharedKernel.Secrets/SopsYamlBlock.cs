using System.Text;
using System.Text.Json;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Secrets;

/// <summary>
/// Reads the indented lines of a <c>sops:</c> block with the shared YAML reader and writes them as the JSON object <c>{"sops": ...}</c>. It keeps
/// to the subset that SOPS writes: block mappings and sequences, single-line plain and quoted scalars without escapes, literal blocks (kept as
/// trimmed lines, for the armored age files), and empty flow collections. It refuses a comment, a tab, an anchor, alias or tag, a repeated key,
/// a value on the line after its key or dash, and collections nested deeper than sixteen levels below the block.
/// </summary>
internal sealed class SopsYamlBlock
{
    private const int MaxDepth = 16;

    private readonly string _text;
    private readonly Utf8JsonWriter _writer;
    private readonly List<(int Start, int End)> _textSpans = [];

    private SopsYamlBlock(string text, Utf8JsonWriter writer)
    {
        _text = text;
        _writer = writer;
    }

    /// <summary>Returns the JSON for the block lines in <paramref name="text"/>, each ended by a line feed, or <see langword="null"/> when there are none or they are outside the subset.</summary>
    public static string? ToJson(string text)
    {
        if (text.Contains('\t', StringComparison.Ordinal))
        {
            return null;
        }

        YamlValue root;
        try
        {
            root = YamlDocument.Read(text);
        }
        catch (FormatException)
        {
            // WHY: The shared reader refuses the text; the caller reports that the metadata is outside the subset.
            return null;
        }

        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("sops");
            SopsYamlBlock block = new(text, writer);
            if (!block.Value(root, 0, inSequence: false) || block.HasComment())
            {
                return null;
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private bool Value(YamlValue node, int depth, bool inSequence)
    {
        if (node.Tag is not null || node.Anchor is not null || node.Kind == YamlValueKind.Alias)
        {
            return false;
        }

        if (node.Kind == YamlValueKind.Scalar || node.IsFlow)
        {
            // WHY: A scalar or an empty flow collection stays on the line of its key or dash.
            return !StartsLine(node.Start) && (node.Kind == YamlValueKind.Scalar ? Scalar(node, inSequence) : EmptyFlow(node));
        }

        // WHY: A nested sequence starts its own line; only a mapping can start on the line of its dash.
        return (node.Kind == YamlValueKind.Mapping || StartsLine(node.Start)) && Collection(node, depth);
    }

    private bool Collection(YamlValue node, int depth)
    {
        if (depth > MaxDepth)
        {
            return false;
        }

        if (node.Kind == YamlValueKind.Sequence)
        {
            _writer.WriteStartArray();
            if (!node.Items.All(item => Value(item, depth + 1, inSequence: true)))
            {
                return false;
            }

            _writer.WriteEndArray();
            return true;
        }

        _writer.WriteStartObject();
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            var name = Key(key);
            if (name is null || !keys.Add(name))
            {
                return false;
            }

            _writer.WritePropertyName(name);
            if (!Value(value, depth + 1, inSequence: false))
            {
                return false;
            }
        }

        _writer.WriteEndObject();
        return true;
    }

    private string? Key(YamlValue key)
    {
        if (key.Kind != YamlValueKind.Scalar || key.Tag is not null || key.Anchor is not null)
        {
            return null;
        }

        return key.IsPlain || IsQuotedWithoutEscapes(key) ? key.Text : null;
    }

    private bool Scalar(YamlValue node, bool inSequence)
    {
        if (node.Start == node.End)
        {
            // WHY: An empty value is null; an empty sequence item is not something SOPS writes.
            _writer.WriteNullValue();
            return !inSequence;
        }

        if (node.IsPlain)
        {
            if (!IsOneLine(node))
            {
                return false;
            }

            if (node.Text is "null" or "~")
            {
                _writer.WriteNullValue();
            }
            else
            {
                _writer.WriteStringValue(node.Text);
            }

            return true;
        }

        switch (_text[node.Start])
        {
            case '|' when !inSequence:
                return Literal(node);
            case '"' or '\'' when IsQuotedWithoutEscapes(node):
                _writer.WriteStringValue(node.Text);
                return true;
            default:
                return false;
        }
    }

    private bool Literal(YamlValue node)
    {
        if (_text[node.Start..LineEnd(node.Start)].TrimEnd(' ') is not ("|" or "|-" or "|+"))
        {
            return false;
        }

        // WHY: The armored age file of a recipient: keep its lines without their indentation, trailing space, or final line break.
        _textSpans.Add((node.Start, node.End));
        _writer.WriteStringValue(string.Join('\n', node.Text.TrimEnd('\n').Split('\n').Select(static line => line.TrimStart(' ').TrimEnd())));
        return true;
    }

    private bool EmptyFlow(YamlValue node)
    {
        var source = _text[node.Start..node.End];
        if (source is not ("[]" or "{}"))
        {
            return false;
        }

        if (source == "[]")
        {
            _writer.WriteStartArray();
            _writer.WriteEndArray();
        }
        else
        {
            _writer.WriteStartObject();
            _writer.WriteEndObject();
        }

        return true;
    }

    private bool IsQuotedWithoutEscapes(YamlValue node)
    {
        var quote = _text[node.Start];
        if (quote is not ('"' or '\'') || !IsOneLine(node) || _text.AsSpan(node.Start + 1, node.End - node.Start - 2).Contains(quote == '"' ? '\\' : '\''))
        {
            return false;
        }

        _textSpans.Add((node.Start, node.End));
        return true;
    }

    private int LineEnd(int offset)
    {
        var end = _text.IndexOf('\n', offset, StringComparison.Ordinal);
        return end < 0 ? _text.Length : end;
    }

    private bool IsOneLine(YamlValue node) => !_text.AsSpan(node.Start, node.End - node.Start).Contains('\n');

    private bool StartsLine(int offset)
    {
        var index = offset - 1;
        while (index >= 0 && _text[index] == ' ')
        {
            index--;
        }

        return index < 0 || _text[index] == '\n';
    }

    /// <summary>Returns whether a comment remains: a number sign that starts a line or follows a space, outside quoted scalars and literal blocks.</summary>
    private bool HasComment()
    {
        for (var index = _text.IndexOf('#', StringComparison.Ordinal); index >= 0; index = _text.IndexOf('#', index + 1, StringComparison.Ordinal))
        {
            var position = index;
            if ((index == 0 || _text[index - 1] is ' ' or '\n') && !_textSpans.Any(span => position >= span.Start && position < span.End))
            {
                return true;
            }
        }

        return false;
    }
}
