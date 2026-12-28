using System.Text;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// A restic exclude pattern of the supported subset, which <see cref="Problem"/> defines. A pattern outside it is refused, because a wrong answer
/// would report a file as backed up that is not.
/// </summary>
internal sealed class ExcludePattern
{
    private const string Many = "**";
    private const string HomeVariable = "$HOME/";

    /// <summary>Stands for a child with any name. No path has this character.</summary>
    private const string AnyChild = "\0";

    private readonly string[] _segments;
    private readonly string[] _composed;

    /// <summary>Creates a pattern that has no <see cref="Problem"/>.</summary>
    /// <param name="text">The pattern as the backup has it.</param>
    /// <param name="platform">The platform. The backup of Windows ignores case.</param>
    /// <param name="home">The declared home directory in place of <c>$HOME</c>. A pattern of <see cref="NeedsHome"/> needs it.</param>
    public ExcludePattern(string text, string platform, string? home)
    {
        Text = text;
        var isBelowHome = platform == BackupPlatform.Linux && NeedsHome(text);
        var segments = Split(isBelowHome ? text[HomeVariable.Length..] : text, platform);

        // WHY: A pattern matches at any depth unless it starts at the root, and then leaves out everything below the match too.
        _segments =
        [
            .. isBelowHome ? BackupPlatform.Segments(platform, home!) : text[0] == '/' ? [] : [Many],
            .. platform == BackupPlatform.Windows ? segments.Select(BackupPlatform.FoldCase) : segments,
            Many,
        ];
        _composed = BackupPlatform.Compose(_segments);
    }

    /// <summary>Gets the pattern as the backup has it.</summary>
    public string Text { get; }

    /// <summary>Reports whether a pattern of Linux starts with <c>$HOME</c>.</summary>
    public static bool NeedsHome(string text) => text.StartsWith(HomeVariable, StringComparison.Ordinal);

    /// <summary>Returns why a pattern is not supported, or <see langword="null"/>.</summary>
    public static string? Problem(string? text, string platform)
    {
        var isWindows = platform == BackupPlatform.Windows;
        return text switch
        {
            null => "must be one line of text.",
            _ when !BackupRules.IsText(text, 1024) || text.Trim() != text => "must be one line of text without white space at its ends.",
            _ when text[0] == '!' => "must not start with !, because a pattern that includes files again is not supported.",
            _ when text.Contains('[', StringComparison.Ordinal) => "must not have [, because character classes are not supported.",
            _ when text == "~" || text.StartsWith("~/", StringComparison.Ordinal) || text.StartsWith(@"~\", StringComparison.Ordinal) =>
                "must not start with ~, because restic does not replace it.",
            _ => (isWindows ? WindowsProblem(text) : LinuxProblem(text)) ?? SegmentsProblem(Split(text, platform)),
        };
    }

    /// <summary>Reports whether restic leaves out a path, by itself or with a directory above it.</summary>
    /// <param name="path">The segments of the path.</param>
    public bool Matches(string[] path) => IsMatch(_segments, path, Many, IsSegmentMatch);

    /// <summary>
    /// Reports whether nothing of a path would be in the backup: the pattern matches it or every possible child. A match counts also when only the form
    /// of the characters differs, because the catalog does not show which form the file system has.
    /// </summary>
    /// <param name="path">The segments of the path.</param>
    public bool Hides(string[] path) =>
        IsMatch(_segments, [.. path, AnyChild], Many, IsSegmentMatch) || IsMatch(_composed, [.. BackupPlatform.Compose(path), AnyChild], Many, IsSegmentMatch);

    private static string? LinuxProblem(string text) => text switch
    {
        _ when text.Contains('\\', StringComparison.Ordinal) => @"must not have \, because escapes are not supported.",
        _ when text.LastIndexOf('$', StringComparison.Ordinal) > 0 || (text[0] == '$' && (text.Length == HomeVariable.Length || !NeedsHome(text))) =>
            "must not have $ except in $HOME/ before a path, because other variables are not supported.",
        _ => null,
    };

    private static string? WindowsProblem(string text) => text switch
    {
        _ when text[0] is '/' or '\\' => "must not start with a separator, because it matches nothing on Windows. Start with a drive, such as C:/.",
        _ when text.IndexOf('%', StringComparison.Ordinal) != text.LastIndexOf('%', StringComparison.Ordinal) => "must not have a variable between %, because restic does not replace it.",
        _ when text.LastIndexOf(':', StringComparison.Ordinal) is var colon and >= 0 && (colon != 1 || !char.IsAsciiLetter(text[0]) || text.Length < 3 || text[2] is not ('/' or '\\')) =>
            "must have : only after the letter of a drive at its start.",
        _ when !BackupPlatform.CanFoldCase(text) => "must not have a capital letter that is newer than Unicode 15, whose case restic can ignore in another way.",
        _ => null,
    };

    private static string? SegmentsProblem(string[] segments) => segments switch
    {
        _ when segments.Any(static segment => segment is "" or "." or "..") => "must not have an empty segment, . or .. in it.",
        _ when segments.Any(static segment => segment != Many && segment.Contains(Many, StringComparison.Ordinal)) => "must have ** only as a whole segment.",
        _ when segments.All(static segment => segment == Many) => "must have more than **.",
        _ => null,
    };

    /// <summary>Returns the segments without the separator at the start and the end, which restic ignores at the end.</summary>
    private static string[] Split(string text, string platform)
    {
        var path = platform == BackupPlatform.Windows ? text.Replace('\\', '/') : text;
        var start = path[0] == '/' ? 1 : 0;
        var end = path.Length > start && path[^1] == '/' ? path.Length - 1 : path.Length;
        return path[start..end].Split('/');
    }

    private static bool IsSegmentMatch(string pattern, string segment) => segment == AnyChild
        ? pattern.Contains('*', StringComparison.Ordinal) && pattern.All(static character => character is '*' or '?')
        : IsMatch([.. pattern.EnumerateRunes()], [.. segment.EnumerateRunes()], new Rune('*'), static (expected, actual) => expected.Value == '?' || expected == actual);

    /// <summary>Matches items against a pattern in which <paramref name="many"/> stands for any number of items, also none.</summary>
    private static bool IsMatch<T>(ReadOnlySpan<T> pattern, ReadOnlySpan<T> items, T many, Func<T, T, bool> matches)
        where T : IEquatable<T>
    {
        var (position, item, lastMany, retry) = (0, 0, -1, 0);
        while (item < items.Length)
        {
            if (position < pattern.Length && pattern[position].Equals(many))
            {
                (lastMany, retry) = (position++, item);
            }
            else if (position < pattern.Length && matches(pattern[position], items[item]))
            {
                position++;
                item++;
            }
            else if (lastMany >= 0)
            {
                // WHY: Only the last wildcard has to take more items: an earlier one that did so could not match more.
                (position, item) = (lastMany + 1, ++retry);
            }
            else
            {
                return false;
            }
        }

        return pattern[position..].IndexOfAnyExcept(many) < 0;
    }
}
