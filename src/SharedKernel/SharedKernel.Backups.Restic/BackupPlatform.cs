using System.Text;

namespace SharedKernel.Backups.Restic;

/// <summary>The platforms of the catalog, which of them a backup can be declared for, and the comparison of their characters.</summary>
internal static class BackupPlatform
{
    /// <summary>The platform of <c>sources</c>.</summary>
    public const string Linux = "linux";

    /// <summary>The platform of <c>windowsTask</c>.</summary>
    public const string Windows = "windows";

    /// <summary>Linux in WSL, whose files the backups of <see cref="Linux"/> hold.</summary>
    public const string Wsl = "wsl";

    /// <summary>A platform without a declared backup.</summary>
    public const string MacOS = "macos";

    /// <summary>A platform without a declared backup, whose entries can have a description in place of a path.</summary>
    public const string Android = "android";

    /// <summary>What a property of the catalog with another platform must be.</summary>
    public const string Expected = "must be linux, wsl, windows, macos, or android.";

    /// <summary>The capital i with a dot, which Go folds to i and .NET keeps.</summary>
    private const int CapitalWithDot = 0x130;

    /// <summary>Gets every platform of the catalog.</summary>
    public static IReadOnlyList<string> All { get; } = [Linux, Wsl, Windows, MacOS, Android];

    /// <summary>Returns the platform of the backups that hold the files of a platform, or <see langword="null"/> when none can be declared.</summary>
    public static string? OfBackup(string platform) => platform switch
    {
        Linux or Wsl => Linux,
        Windows => Windows,
        _ => null,
    };

    /// <summary>Returns the platform of an absolute path.</summary>
    public static string Of(string path) => path[0] == '/' ? Linux : Windows;

    /// <summary>Returns a text with the case folded as <c>--iexclude</c> does it: the lower case of each character by itself.</summary>
    /// <exception cref="InvalidOperationException">The text is not one of <see cref="CanFoldCase"/>.</exception>
    public static string FoldCase(string text) => CanFoldCase(text)
        ? string.Concat(text.EnumerateRunes().Select(static rune => rune.Value == CapitalWithDot ? new Rune('i') : Rune.ToLowerInvariant(rune)))
        : throw new InvalidOperationException($"{text} has a capital letter that is newer than Unicode 15, whose case restic can ignore in another way.");

    /// <summary>
    /// Reports whether the lower case of a text is sure to be that of restic. The Unicode version of its Go runtime decides about newer letters.
    /// </summary>
    public static bool CanFoldCase(string text) => !text.EnumerateRunes().Any(
        static rune => rune.Value is 0x1C89 or (>= 0xA7CB and <= 0xA7DC) or (>= 0x10D50 and <= 0x10D65) or (>= 0x16EA0 and <= 0x16EDF));
}
