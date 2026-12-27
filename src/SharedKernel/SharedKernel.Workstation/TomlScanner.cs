using System.Buffers;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>
/// Finds the statements of a TOML text without judging the values, so that a statement can be removed and all other text stays. It refuses
/// what it cannot delimit for certain, and anything but a comment behind a value. An error in a number, a date, or an escape, one between the
/// brackets of a value, and a key that is there twice are not found: they rely on Codex, which refuses an invalid file.
/// </summary>
/// <param name="text">The text.</param>
internal sealed class TomlScanner(string text)
{
    private const int DelimiterLength = 3;
    private const int DateLength = 10;

    private static readonly SearchValues<char> Bare = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-");

    private static readonly SearchValues<char> Plain = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-+.:");

    private int _position;

    /// <summary>Gets the current character, or NUL behind the text.</summary>
    private char Current => _position < text.Length ? text[_position] : '\0';

    private bool IsAtEnd => _position >= text.Length;

    private bool IsBehindStatement => IsAtEnd || Current is '#' or '\r' or '\n';

    /// <summary>Returns the statements in their order.</summary>
    /// <exception cref="InvalidOperationException">The text is not TOML that can be read for certain. The message names only the line.</exception>
    public static List<TomlStatement> Read(string text)
    {
        // WHY: TOML allows none of them anywhere, and a lone carriage return could hide a line from the user in a comment.
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is < ' ' and not ('\t' or '\n') or '\u007f' && !text.AsSpan(index).StartsWith("\r\n"))
            {
                throw Refused(text, index, "has a control character or a carriage return without a line feed");
            }
        }

        return new TomlScanner(text).Read();
    }

    /// <summary>Returns the entries of the value of a statement, or the value itself when it is no list. A text on one line has the form of JSON.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">An entry cannot be delimited.</exception>
    public static IReadOnlyList<string> Entries(string value)
    {
        if (value is not ['[', .., ']'])
        {
            return [Comparable(value)];
        }

        List<string> entries = [];
        TomlScanner scanner = new(value[1..^1]);
        while (scanner.IsBeforeEntry())
        {
            entries.Add(Comparable(scanner.Value(0)));
        }

        return entries;
    }

    /// <summary>Creates the refusal of a statement.</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">A place in the line that the message names.</param>
    /// <param name="problem">What is wrong, without a quote of the text.</param>
    public static InvalidOperationException Refused(string text, int position, string problem) => new(string.Create(
        CultureInfo.InvariantCulture, $"line {text.AsSpan(0, position).Count('\n') + 1} of the installed file {problem}. The file was not changed."));

    /// <summary>Returns a text in the form of JSON, so that two ways to write it are equal, and any other value as it is.</summary>
    private static string Comparable(string value)
    {
        if (value.StartsWith("\"\"\"", StringComparison.Ordinal) || value.StartsWith("'''", StringComparison.Ordinal))
        {
            return value;
        }

        try
        {
            return value[0] switch
            {
                '\'' => JsonValue.Create(value[1..^1]).ToJsonString(),
                '"' => JsonValue.Create(JsonNode.Parse(value)!.GetValue<string>()).ToJsonString(),
                _ => value,
            };
        }
        catch (JsonException)
        {
            // WHY: TOML has escapes that JSON does not have.
            return value;
        }
    }

    /// <summary>Skips what separates two entries of a list, and reports whether another one follows.</summary>
    private bool IsBeforeEntry()
    {
        while (Current is ' ' or '\t' or '\r' or '\n' or ',' or '#')
        {
            if (Current == '#')
            {
                SkipLine();
            }
            else
            {
                _position++;
            }
        }

        return !IsAtEnd;
    }

    private List<TomlStatement> Read()
    {
        List<TomlStatement> statements = [];
        string[] table = [];
        while (!IsAtEnd)
        {
            var start = _position;
            SkipBlank();
            if (IsBehindStatement)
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
        var end = value == TomlStatement.Table ? "]" : "]]";
        if (!text.AsSpan(_position).StartsWith(end))
        {
            throw Unreadable(start);
        }

        _position += end.Length;
        return (path, value);
    }

    private string[] Key(int start)
    {
        List<string> parts = [];
        do
        {
            _position += parts.Count == 0 ? 0 : 1;
            SkipBlank();
            parts.Add(Current is '"' or '\'' ? QuotedKey(start) : Word(Bare, start));
            SkipBlank();
        }
        while (Current == '.');
        return [.. parts];
    }

    /// <summary>Returns the characters of a kind that stand here. There must be at least one.</summary>
    private string Word(SearchValues<char> characters, int start)
    {
        var rest = text.AsSpan(_position);
        var length = rest.IndexOfAnyExcept(characters) is >= 0 and var end ? end : rest.Length;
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
        if (text.AsSpan(from).StartsWith(new string(Current, DelimiterLength)))
        {
            throw Unreadable(start);
        }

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

    /// <summary>Returns one value. What stands behind it is left to the check of the line end, so a bracket there opens nothing.</summary>
    private string Value(int start)
    {
        SkipBlank();
        var from = _position;
        switch (Current)
        {
            case '"' or '\'':
                SkipText(start);
                break;
            case '[' or '{':
                SkipBrackets(start);
                break;
            default:
                SkipPlain(start);
                break;
        }

        return text[from.._position];
    }

    /// <summary>Skips a number, a truth value, or a date, whose time can stand behind one space.</summary>
    private void SkipPlain(int start)
    {
        var date = Word(Plain, start);
        if (date.Length == DateLength && date[4] == '-' && Current == ' ' && _position + 1 < text.Length && char.IsAsciiDigit(text[_position + 1]))
        {
            _position++;
            _ = Word(Plain, start);
        }
    }

    /// <summary>Skips a list or an inline table, with everything in it.</summary>
    private void SkipBrackets(int start)
    {
        Stack<char> closing = [];
        do
        {
            switch (Current)
            {
                case '"' or '\'':
                    SkipText(start);
                    break;
                case '#':
                    SkipLine();
                    break;
                default:
                    if (IsAtEnd || !IsNested(closing))
                    {
                        throw Unreadable(start);
                    }

                    _position++;
                    break;
            }
        }
        while (closing.Count > 0);
    }

    /// <summary>Follows the brackets, and reports whether the current character closes only the one that was opened last.</summary>
    private bool IsNested(Stack<char> closing)
    {
        switch (Current)
        {
            case '[':
                closing.Push(']');
                return true;
            case '{':
                closing.Push('}');
                return true;
            case ']' or '}':
                return closing.TryPop(out var expected) && expected == Current;
            default:
                return true;
        }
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
