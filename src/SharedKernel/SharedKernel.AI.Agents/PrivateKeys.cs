using System.Text.RegularExpressions;

namespace SharedKernel.AI.Agents;

/// <summary>
/// Finds private keys. The scanner wants a whole and correct key. In a session a key can have line numbers, written-out line breaks, or a missing
/// start or end. Every step here takes linear time, because an agent reads files that someone made to slow it down.
/// </summary>
internal static partial class PrivateKeys
{
    // Enough for a line break, a line number and some spaces.
    private const int Gap = 40;

    // The last line of a key can be too short to be recognized.
    private const int LastLine = 64;

    /// <summary>Finds the keys in a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Where they are, in order and without overlaps.</returns>
    internal static IEnumerable<(int Start, int End)> Find(string text)
    {
        var marks = Mark().Matches(text);
        if (marks.Count == 0)
        {
            yield break;
        }

        var lines = new Queue<Match>(Line().Matches(text));
        for (var index = 0; index < marks.Count; index++)
        {
            var mark = marks[index];
            var next = index + 1 < marks.Count ? marks[index + 1] : null;
            if (IsStart(mark) && next is not null && !IsStart(next))
            {
                yield return (mark.Index, End(next));
                Take(lines, End(next));
                index++;
            }
            else if (IsStart(mark))
            {
                Take(lines, End(mark));
                var end = Take(lines, next?.Index ?? text.Length).Aggregate(End(mark), static (end, line) => line.Index - end <= Gap ? End(line) : end);
                if (end > End(mark))
                {
                    yield return (mark.Index, end);
                }
            }
            else
            {
                var start = Take(lines, mark.Index).AsEnumerable().Reverse()
                    .Aggregate((Start: mark.Index, Gap: Gap + LastLine), static (part, line) => part.Start - End(line) <= part.Gap ? (line.Index, Gap) : part).Start;
                if (start < mark.Index)
                {
                    yield return (start, End(mark));
                }
            }
        }
    }

    private static bool IsStart(Match mark) => mark.Value.StartsWith("-----BEGIN", StringComparison.Ordinal);

    private static int End(Match match) => match.Index + match.Length;

    private static List<Match> Take(Queue<Match> lines, int before)
    {
        var taken = new List<Match>();
        while (lines.TryPeek(out var line) && line.Index < before)
        {
            taken.Add(lines.Dequeue());
        }

        return taken;
    }

    [GeneratedRegex("-----(?:BEGIN|END) [A-Z0-9 ]{0,40}?PRIVATE KEY[A-Z ]{0,20}-----", RegexOptions.CultureInvariant)]
    private static partial Regex Mark();

    [GeneratedRegex("[A-Za-z0-9+/=]{40,}", RegexOptions.CultureInvariant)]
    private static partial Regex Line();
}
