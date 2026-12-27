using System.Buffers;
using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// Finds the statements of a TOML text without judging the values, so that a statement can be removed and all other text stays. It refuses
/// what it cannot delimit for certain. A text with an error inside a value is not found.
/// </summary>
/// <param name="text">The text.</param>
internal sealed class TomlScanner(string text)
{
    private const int DelimiterLength = 3;

    private static readonly SearchValues<char> Bare = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-");

    private int _position;

    /// <summary>Gets the current character, or NUL behind the text.</summary>
    private char Current => _position < text.Length ? text[_position] : '\0';

    private bool IsAtEnd => _position >= text.Length;

    /// <summary>Returns the statements in their order.</summary>
    /// <exception cref="InvalidOperationException">The text is not TOML that can be read for certain. The message names only the line.</exception>
    public static List<TomlStatement> Read(string text) => new TomlScanner(text).Read();

    /// <summary>Creates the refusal of a statement.</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">A place in the line that the message names.</param>
    /// <param name="problem">What is wrong, without a quote of the text.</param>
    public static InvalidOperationException Refused(string text, int position, string problem) => new(string.Create(
        CultureInfo.InvariantCulture, $"line {text.AsSpan(0, position).Count('\n') + 1} of the installed file {problem}. The file was not changed."));

    private List<TomlStatement> Read()
    {
        List<TomlStatement> statements = [];
        string[] table = [];
        while (!IsAtEnd)
        {
            var start = _position;
            SkipBlank();
            if (Current is '#' or '\r' or '\n' || IsAtEnd)
            {
                EndLine(start);
                continue;
            }

            string[] path;
            string value;
            if (Current == '[')
            {
                (path, value) = Header(start);
                table = path;
            }
            else
            {
                path = [.. table, .. Key(start)];
                Expect('=', start);
                value = Value(start);
            }

            EndLine(start);
            statements.Add(new TomlStatement(path, value, start, _position));
        }

        return statements;
    }

    private (string[] Path, string Value) Header(int start)
    {
        var value = text.AsSpan(_position).StartsWith(TomlStatement.TableEntry) ? TomlStatement.TableEntry : TomlStatement.Table;
        _position += value.Length;
        var path = Key(start);
        foreach (var _ in value)
        {
            Expect(']', start);
        }

        return (path, value);
    }

    private string[] Key(int start)
    {
        List<string> parts = [];
        do
        {
            _position += parts.Count == 0 ? 0 : 1;
            SkipBlank();
            parts.Add(Current is '"' or '\'' ? QuotedKey(start) : BareKey(start));
            SkipBlank();
        }
        while (Current == '.');
        return [.. parts];
    }

    private string BareKey(int start)
    {
        var rest = text.AsSpan(_position);
        var length = rest.IndexOfAnyExcept(Bare) is >= 0 and var end ? end : rest.Length;
        if (length == 0)
        {
            throw Unreadable(start);
        }

        _position += length;
        return rest[..length].ToString();
    }

    /// <summary>Returns a quoted part as it is written. Only an escape of a character by its number could hide a plain name in it.</summary>
    private string QuotedKey(int start)
    {
        var from = _position;
        SkipText(start);
        var key = text[(from + 1)..(_position - 1)];
        for (var index = text[from] == '"' ? NextEscape(key, 0) : -1; index >= 0; index = NextEscape(key, index + 2))
        {
            if (key[index + 1] is 'u' or 'U' or 'x')
            {
                throw Refused(text, start, "has a key with a character that is written as its number. Write the character itself");
            }
        }

        return key;
    }

    private static int NextEscape(string key, int from) => key.AsSpan(from).IndexOf('\\') is >= 0 and var offset ? from + offset : -1;

    private string Value(int start)
    {
        SkipBlank();
        var from = _position;
        var depth = 0;
        while (!IsAtEnd && (depth > 0 || Current is not ('#' or '\n')))
        {
            switch (Current)
            {
                case '"' or '\'':
                    SkipText(start);
                    continue;
                case '#':
                    SkipLine();
                    continue;
                case '[' or '{':
                    depth++;
                    break;
                case ']' or '}':
                    depth--;
                    break;
                default:
                    break;
            }

            if (depth < 0)
            {
                throw Unreadable(start);
            }

            _position++;
        }

        var value = text[from.._position].TrimEnd();
        return depth == 0 && value.Length != 0 ? value : throw Unreadable(start);
    }

    /// <summary>Skips a text in one of the four kinds of quotation marks.</summary>
    private void SkipText(int start)
    {
        var quote = Current;
        var delimiter = new string(quote, DelimiterLength);
        var isMultiline = text.AsSpan(_position).StartsWith(delimiter);
        _position += isMultiline ? DelimiterLength : 1;
        while (isMultiline ? !text.AsSpan(Math.Min(_position, text.Length)).StartsWith(delimiter) : Current != quote)
        {
            if (IsAtEnd || (!isMultiline && Current == '\n'))
            {
                throw Unreadable(start);
            }

            // WHY: An escaped line break must still end a text that has only one line.
            _position += quote == '"' && Current == '\\' && (isMultiline || !text.AsSpan(_position + 1).StartsWith("\n")) ? 2 : 1;
        }

        _position += isMultiline ? DelimiterLength : 1;

        // WHY: Up to two quotation marks can stand right before the ones that end the text.
        for (var extra = 0; isMultiline && extra < DelimiterLength - 1 && Current == quote; extra++)
        {
            _position++;
        }
    }

    private void SkipBlank()
    {
        while (Current is ' ' or '\t')
        {
            _position++;
        }
    }

    private void SkipLine()
    {
        while (!IsAtEnd && Current != '\n')
        {
            _position++;
        }
    }

    private void EndLine(int start)
    {
        SkipBlank();
        if (Current == '#')
        {
            SkipLine();
        }
        else if (Current == '\r')
        {
            _position++;
        }

        if (!IsAtEnd)
        {
            Expect('\n', start);
        }
    }

    private void Expect(char expected, int start)
    {
        SkipBlank();
        if (Current != expected || IsAtEnd)
        {
            throw Unreadable(start);
        }

        _position++;
    }

    private InvalidOperationException Unreadable(int start) => Refused(text, start, "is not TOML that can be changed safely");
}
