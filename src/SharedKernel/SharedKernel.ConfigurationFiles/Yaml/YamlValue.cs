namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>A YAML value with its text offsets in the original configuration document.</summary>
public sealed class YamlValue
{
    /// <summary>Creates a parsed value with its source location.</summary>
    internal YamlValue(YamlValueKind kind, int start, int end, string text = "", bool isPlain = false, bool isFlow = false)
    {
        Kind = kind;
        Start = start;
        End = end;
        Text = text;
        IsPlain = isPlain;
        IsFlow = isFlow;
    }

    /// <summary>The syntactic value kind.</summary>
    public YamlValueKind Kind { get; }

    /// <summary>The first UTF-16 offset, including any node properties.</summary>
    public int Start { get; }

    /// <summary>The exclusive end offset.</summary>
    public int End { get; }

    /// <summary>The decoded scalar text or referenced anchor name.</summary>
    public string Text { get; }

    /// <summary>Whether the value is an unquoted plain scalar.</summary>
    public bool IsPlain { get; }

    /// <summary>Whether the collection uses brackets or braces.</summary>
    public bool IsFlow { get; }

    /// <summary>Sequence members in source order.</summary>
    public IReadOnlyList<YamlValue> Items { get; internal init; } = [];

    /// <summary>Mapping entries in source order, preserving keys for consumer validation.</summary>
    public IReadOnlyList<KeyValuePair<YamlValue, YamlValue>> Entries { get; internal init; } = [];

    /// <summary>The explicit tag, including its initial exclamation mark.</summary>
    public string? Tag { get; private init; }

    /// <summary>The declared anchor name without its initial ampersand.</summary>
    public string? Anchor { get; private init; }

    /// <summary>Associates explicit source properties with a value.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal YamlValue WithProperties(int start, string? tag, string? anchor)
    {
        if (tag is null && anchor is null)
        {
            return this;
        }

        if (Kind == YamlValueKind.Alias || Tag is not null || Anchor is not null)
        {
            throw new FormatException("Unexpected YAML node properties.");
        }

        return new(Kind, start, End, Text, IsPlain, IsFlow) { Items = Items, Entries = Entries, Tag = tag, Anchor = anchor };
    }
}
