using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes a one-line string as a block-context YAML scalar with unicode allowed and no line folding: plain when that cannot change its meaning, otherwise single-quoted.</summary>
/// <remarks>The rules follow the YAML 1.1 scalar analysis and implicit resolution (so <c>yes</c>, <c>on</c> and <c>~</c> are quoted too) for one-line printable text, which is all the generators accept. A value that would read back as a boolean, number, null or date, or that holds an indicator, is quoted.</remarks>
internal static partial class YamlScalarStyle
{

    private const string LeadingIndicatorCharacters = "#,[]{}&*!|>'\"%@`";

    /// <summary>Writes the scalar.</summary>
    /// <param name="value">One line of printable text.</param>
    /// <returns>The plain or single-quoted scalar.</returns>
    internal static string Write(string value) => AllowsPlain(value) && !ResolvesToAnotherType(value) ? value : "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static bool ResolvesToAnotherType(string value)
        => value.Length == 0 || Bool().IsMatch(value) || Float().IsMatch(value) || Int().IsMatch(value) || value is "<<" or "=" or "~" or "null" or "Null" or "NULL" || Timestamp().IsMatch(value);

    private static bool AllowsPlain(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        var (blockIndicators, flowIndicators) = text.StartsWith("---", StringComparison.Ordinal) || text.StartsWith("...", StringComparison.Ordinal) ? (true, true) : (false, false);
        var preceded = true;
        var followed = text.Length == 1 || IsBreakOrSpace(text[1]);
        for (var index = 0; index < text.Length; index++)
        {
            var (block, flow) = Indicators(text[index], index == 0, preceded, followed);
            blockIndicators |= block;
            flowIndicators |= flow;
            preceded = IsBreakOrSpace(text[index]);
            followed = index + 2 >= text.Length || IsBreakOrSpace(text[index + 2]);
        }

        var edgeSpace = text[0] == ' ' || text[^1] == ' ';
        return !(edgeSpace || blockIndicators);
    }

    private static bool IsBreakOrSpace(char ch) => ch is '\0' or ' ' or '\t' or '\r' or '\n' or (char)0x85 or (char)0x2028 or (char)0x2029;

    private static (bool Block, bool Flow) Indicators(char ch, bool first, bool preceded, bool followed)
        => first ? LeadingIndicators(ch, followed) : InnerIndicators(ch, preceded, followed);

    private static (bool Block, bool Flow) LeadingIndicators(char ch, bool followed)
        => ch switch
        {
            _ when LeadingIndicatorCharacters.Contains(ch, StringComparison.Ordinal) => (true, true),
            '?' or ':' => (followed, true),
            '-' when followed => (true, true),
            _ => (false, false)
        };

    private static (bool Block, bool Flow) InnerIndicators(char ch, bool preceded, bool followed)
        => ch switch
        {
            ',' or '?' or '[' or ']' or '{' or '}' => (false, true),
            ':' => (followed, true),
            '#' when preceded => (true, true),
            _ => (false, false)
        };

    [GeneratedRegex("^(?:yes|Yes|YES|no|No|NO|true|True|TRUE|false|False|FALSE|on|On|ON|off|Off|OFF)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Bool();

    [GeneratedRegex(@"^(?:[-+]?(?:[0-9][0-9_]*)\.[0-9_]*(?:[eE][-+][0-9]+)?|\.[0-9][0-9_]*(?:[eE][-+][0-9]+)?|[-+]?[0-9][0-9_]*(?::[0-5]?[0-9])+\.[0-9_]*|[-+]?\.(?:inf|Inf|INF)|\.(?:nan|NaN|NAN))$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Float();

    [GeneratedRegex(@"^(?:[-+]?0b[0-1_]+|[-+]?0[0-7_]+|[-+]?(?:0|[1-9][0-9_]*)|[-+]?0x[0-9a-fA-F_]+|[-+]?[1-9][0-9_]*(?::[0-5]?[0-9])+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Int();

    [GeneratedRegex(@"^(?:[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]|[0-9][0-9][0-9][0-9]-[0-9][0-9]?-[0-9][0-9]?(?:[Tt]|[ \t]+)[0-9][0-9]?:[0-9][0-9]:[0-9][0-9](?:\.[0-9]*)?(?:[ \t]*(?:Z|[-+][0-9][0-9]?(?::[0-9][0-9])?))?)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Timestamp();
}
