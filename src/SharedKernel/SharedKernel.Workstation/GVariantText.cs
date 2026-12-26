using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>
/// Checks the syntax of a GVariant in its text form, so a value that lost its quotes is found before a write. The types of the elements are
/// left to <c>dconf</c>, which parses the value again.
/// </summary>
internal ref partial struct GVariantText
{
    private const int MaxLength = 64 * 1024;
    private const int MaxDepth = 32;

    private readonly string _text;
    private int _position;
    private int _depth;

    private GVariantText(string text)
    {
        _text = text;
    }

    private readonly char Current => _position < _text.Length ? _text[_position] : '\0';

    /// <summary>Reports whether a text is one value without surrounding spaces and control characters.</summary>
    public static bool IsValid(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength || text.Any(char.IsControl) || text[0] == ' ' || text[^1] == ' ')
        {
            return false;
        }

        GVariantText reader = new(text);
        return reader.Value() && reader._position == text.Length;
    }

    /// <summary>Reads one value and the spaces after it.</summary>
    private bool Value()
    {
        if (_depth == MaxDepth)
        {
            return false;
        }

        _depth++;
        var isValue = Current switch
        {
            '[' => Items(']'),
            '(' => Items(')'),
            '{' => Entries(),
            '<' => Skip('<') && Value() && Skip('>'),
            '\'' or '"' => Match(Quoted()),
            '@' => Match(TypePrefix()) && Value(),
            _ => Match(Prefix()) ? Value() : Match(Bytes()) || Match(Word()),
        };
        _depth--;
        return isValue;
    }

    /// <summary>Reads the values of an array or a tuple. A tuple with one value ends with a comma.</summary>
    private bool Items(char end)
    {
        _ = Skip(Current);
        while (!Skip(end))
        {
            if (!Value() || (!Skip(',') && Current != end))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a dictionary, or a single entry, which has a comma instead of the colon.</summary>
    private bool Entries()
    {
        _ = Skip('{');
        while (!Skip('}'))
        {
            if (!Value() || !(Skip(':') || Skip(',')) || !Value() || (!Skip(',') && Current != '}'))
            {
                return false;
            }
        }

        return true;
    }

    private bool Skip(char expected)
    {
        if (Current != expected || _position == _text.Length)
        {
            return false;
        }

        _position++;
        while (Current == ' ')
        {
            _position++;
        }

        return true;
    }

    private bool Match(Regex pattern)
    {
        var match = pattern.Match(_text, _position);
        _position += match.Length;
        return match.Success;
    }

    // WHY: The atomic groups keep a long text without its closing quote from being read again and again.
    [GeneratedRegex(@"\G(?:'(?>(?:[^'\\]|\\.)*)'|""(?>(?:[^""\\]|\\.)*)"") *", RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\Gb(?:'(?>(?:[^'\\]|\\.)*)'|""(?>(?:[^""\\]|\\.)*)"") *", RegexOptions.CultureInvariant)]
    private static partial Regex Bytes();

    [GeneratedRegex(@"\G@[a-z(){}?*]+ +", RegexOptions.CultureInvariant)]
    private static partial Regex TypePrefix();

    [GeneratedRegex(@"\G(?:boolean|byte|int16|uint16|int32|uint32|handle|int64|uint64|double|string|objectpath|signature|just) +", RegexOptions.CultureInvariant)]
    private static partial Regex Prefix();

    [GeneratedRegex(@"\G(?:true|false|nothing|[-+]?(?:0x[0-9a-fA-F]+|[0-9]+(?:\.[0-9]*)?(?:[eE][-+]?[0-9]+)?|\.[0-9]+(?:[eE][-+]?[0-9]+)?|inf|nan))(?![0-9A-Za-z_.+-]) *", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
