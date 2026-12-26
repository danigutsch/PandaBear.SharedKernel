using System.Text;

namespace SharedKernel.Workstation;

/// <summary>The managed block of a PowerShell profile. Everything outside it belongs to the user.</summary>
/// <param name="markers">The comments around it.</param>
/// <param name="source">The declared content.</param>
internal sealed class ProfileBlock(PowerShellDeclaration markers, string source)
{
    private readonly string _body = Normalized(source);

    /// <summary>Returns the starts of all lines that can be a marker.</summary>
    public int[] Candidates(string text) => [.. Lines(text, IsBegin), .. Lines(text, IsEnd)];

    /// <summary>Returns the profile with the block. An existing block is replaced in its place.</summary>
    /// <param name="profile">The installed profile.</param>
    /// <param name="syntax">What the parser found at the candidates.</param>
    /// <exception cref="InvalidOperationException">The markers are not clear, or the block was changed by hand.</exception>
    public string Update(ProfileText profile, PowerShellSyntax syntax)
    {
        var text = profile.Text;
        string block = $"{markers.Begin} {Digest(_body)}{profile.NewLine}{_body.ReplaceLineEndings(profile.NewLine)}{profile.NewLine}{markers.End}";
        int[] begins = [.. Lines(text, IsBegin)];
        int[] ends = [.. Lines(text, IsEnd)];
        if (begins.Length == 0 && ends.Length == 0)
        {
            return profile.Insert(block, syntax.Stop);
        }

        if (begins is not [var begin] || ends is not [var end] || end < begin || !syntax.Comments.Contains(begin) || !syntax.Comments.Contains(end) || syntax.Stop < end)
        {
            throw new InvalidOperationException("The markers of the managed block are repeated, incomplete, or inside other code. Review the profile first.");
        }

        var body = begin + LineAt(text, begin).Length;
        var recorded = LineAt(text, begin)[markers.Begin.Length..].Trim();
        return recorded.Equals(Digest(Normalized(text[body..end])), StringComparison.Ordinal)
            ? $"{text[..begin]}{block}{text[(end + markers.End.Length)..]}"
            : throw new InvalidOperationException("The managed block was changed by hand. Move your changes out of it, and remove the block with its markers.");
    }

    private static string Normalized(string text) => text.ReplaceLineEndings("\n").Trim('\n');

    private static string Digest(string body) => AuthorizedKeysText.Digest(Encoding.UTF8.GetBytes(body));

    private static string LineAt(string text, int start)
    {
        var end = text.IndexOf('\n', start, StringComparison.Ordinal);
        return (end < 0 ? text[start..] : text[start..end]).TrimEnd('\r');
    }

    private static IEnumerable<int> Lines(string text, Func<string, bool> isMatch)
    {
        for (var start = 0; start < text.Length;)
        {
            if (isMatch(LineAt(text, start)))
            {
                yield return start;
            }

            var end = text.IndexOf('\n', start, StringComparison.Ordinal);
            start = end < 0 ? text.Length : end + 1;
        }
    }

    private bool IsBegin(string line) => line == markers.Begin || line.StartsWith(markers.Begin + " ", StringComparison.Ordinal);

    private bool IsEnd(string line) => line == markers.End;
}
