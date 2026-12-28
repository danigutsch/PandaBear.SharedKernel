using System.Text;

namespace SharedKernel.Backups.Restic;

/// <summary>The platforms that a backup can be declared for, and the comparison of their paths.</summary>
internal static class BackupPlatform
{
    /// <summary>The platform of <c>sources</c>.</summary>
    public const string Linux = "linux";

    /// <summary>The platform of <c>windowsTask</c>.</summary>
    public const string Windows = "windows";

    /// <summary>The problem of a property with another platform.</summary>
    public const string Problem = "platform must be linux or windows.";

    /// <summary>The capital i with a dot, which Go folds to i and .NET keeps.</summary>
    private const int CapitalWithDot = 0x130;

    /// <summary>Reports whether a value is a platform.</summary>
    public static bool IsKnown(string? platform) => platform is Linux or Windows;

    /// <summary>Returns the platform of an absolute path.</summary>
    public static string Of(string path) => path[0] == '/' ? Linux : Windows;

    /// <summary>Returns the segments of an absolute path from the root down, with the case folded for Windows.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="path">The absolute path.</param>
    /// <exception cref="InvalidOperationException">The path has a character whose case cannot be folded as restic does.</exception>
    public static string[] Segments(string platform, string path) => platform == Windows
        ? FoldCase(path).Split('\\', '/')
        : path[1..].Split('/');

    /// <summary>Returns the segments with composed characters, so that two forms of the same text are equal.</summary>
    public static string[] Compose(string[] segments) => [.. segments.Select(static segment => segment.Normalize(NormalizationForm.FormC))];

    /// <summary>Returns a text with the case folded as <c>--iexclude</c> does it: the lower case of each character by itself.</summary>
    /// <exception cref="InvalidOperationException">The text is not one of <see cref="CanFoldCase"/>.</exception>
    public static string FoldCase(string text) => CanFoldCase(text)
        ? string.Concat(text.EnumerateRunes().Select(static rune => rune.Value == CapitalWithDot ? new Rune('i') : Rune.ToLowerInvariant(rune)))
        : throw new InvalidOperationException($"{text} has a capital letter that is newer than Unicode 15, whose case restic can ignore in another way.");

    /// <summary>
    /// Reports whether the lower case of a text is sure to be that of restic. The Unicode version of its Go runtime decides about newer letters.
    /// </summary>
    public static bool CanFoldCase(string text) => !text.EnumerateRunes().Any(
        static rune => rune.Value is 0x1C89 or (>= 0xA7CB and <= 0xA7DC) or (>= 0x10D50 and <= 0x10D65) or (>= 0x16EA0 and <= 0x16EB5));
    /// <summary>Reports whether a path is a directory or below it.</summary>
    public static bool IsWithin(string[] directory, string[] path) => path.AsSpan().StartsWith(directory);
}
