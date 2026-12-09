using System.Text;

namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Decodes native YAML quoting, escaped Unicode scalars and line folding.</summary>
internal static class YamlQuotedScalar
{
    /// <summary>Reads one single- or double-quoted scalar and its decoded text.</summary>
    /// <exception cref="FormatException">The quoted value or an escape sequence is invalid.</exception>
    internal static YamlValue Read(string source, ref int offset)
    {
        var start = offset;
        var quote = source[offset++];
        var text = new StringBuilder();
        while (offset < source.Length)
        {
            var value = source[offset++];
            if (value == quote)
            {
                if (quote != '\'' || offset == source.Length || source[offset] != '\'')
                {
                    return new(YamlValueKind.Scalar, start, offset, text.ToString());
                }

                offset++;
                text.Append(quote);
            }
            else if (value == '\\' && quote == '"')
            {
                Escape(source, ref offset, text);
            }
            else if (YamlLineSeparation.IsBreak(value) || YamlLineSeparation.IsSpace(value))
            {
                AppendWhitespace(source, ref offset, text);
            }
            else
            {
                text.Append(value);
            }
        }

        throw new FormatException("A quoted YAML scalar is unterminated.");
    }

    private static void AppendWhitespace(string source, ref int offset, StringBuilder text)
    {
        var start = --offset;
        while (offset < source.Length && YamlLineSeparation.IsSpace(source[offset]))
        {
            offset++;
        }

        if (offset < source.Length && YamlLineSeparation.IsBreak(source[offset]))
        {
            Fold(source, ref offset, text, escaped: false);
            return;
        }

        text.Append(source.AsSpan(start, offset - start));
    }

    private static void Fold(string source, ref int offset, StringBuilder text, bool escaped)
    {
        offset = YamlLineSeparation.FollowingContent(source, offset, out var breaks, out _);
        if (YamlLineSeparation.IsDocumentMarker(source, offset))
        {
            throw new FormatException("A document boundary interrupts a quoted YAML scalar.");
        }

        if (breaks > 1)
        {
            text.Append('\n', breaks - 1);
        }
        else if (!escaped)
        {
            text.Append(' ');
        }
    }

    private static void Escape(string source, ref int offset, StringBuilder text)
    {
        if (offset == source.Length)
        {
            throw new FormatException("The YAML escape is incomplete.");
        }

        if (YamlLineSeparation.IsBreak(source[offset]))
        {
            Fold(source, ref offset, text, escaped: true);
            return;
        }

        var code = source[offset++];
        if (code is 'x' or 'u' or 'U')
        {
            var digits = code == 'x' ? 2 : code == 'u' ? 4 : 8;
            text.Append(UnicodeEscape(source, ref offset, digits));
            return;
        }

        text.Append(DecodeCharacter(code));
    }

    private static char DecodeCharacter(char code)
    {
        return code switch
        {
            '0' => '\0',
            'a' => '\a',
            'b' => '\b',
            't' or '\t' => '\t',
            'n' => '\n',
            'v' => '\v',
            'f' => '\f',
            'r' => '\r',
            'e' => '\u001b',
            ' ' or '/' or '"' or '\\' => code,
            'N' => '\u0085',
            '_' => '\u00a0',
            'L' => '\u2028',
            'P' => '\u2029',
            _ => throw new FormatException("The YAML escape is unsupported.")
        };
    }

    private static string UnicodeEscape(string source, ref int offset, int digits)
    {
        if (source.Length - offset < digits || !uint.TryParse(source.AsSpan(offset, digits),
            System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var value) ||
            value > 0x10ffff || !Rune.IsValid((int)value))
        {
            throw new FormatException("The YAML Unicode escape does not identify a Unicode scalar.");
        }

        offset += digits;
        return new Rune((int)value).ToString();
    }
}
