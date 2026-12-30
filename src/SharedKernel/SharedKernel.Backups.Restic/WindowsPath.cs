namespace SharedKernel.Backups.Restic;

/// <summary>Checks Windows paths by their text, so that a declaration for Windows can be checked anywhere.</summary>
internal static class WindowsPath
{
    /// <summary>
    /// The profile folder in a comparison that must not depend on the account that makes it. Its last segment stands for the name of the account.
    /// </summary>
    public const string AnyHome = @"C:\Users\~";

    private const int RootLength = 3;
    private const string Reserved = "<>:\"/|?*";
    private const string PortNumbers = "123456789\u00b9\u00b2\u00b3";

    /// <summary>Reports whether a value is an absolute path on a drive letter with plain segments, which needs no escape between quotes.</summary>
    public static bool IsAbsolute(string? value) => value is { Length: > 3 and <= 240 }
        && char.IsAsciiLetter(value[0])
        && value[1] == ':'
        && value[2] == '\\'
        && value[3..].Split('\\').All(IsName);

    /// <summary>Reports whether a value is <c>~</c> or starts with <c>~/</c> or <c>~\</c>, which stand for the profile folder of an account.</summary>
    public static bool IsHome(string value) => value == "~" || value.StartsWith("~/", StringComparison.Ordinal) || value.StartsWith(@"~\", StringComparison.Ordinal);

    /// <summary>Reports whether a value is a path of <see cref="IsAbsolute"/>, or one of <see cref="IsHome"/> with plain segments below the profile folder.</summary>
    public static bool IsAbsoluteOrHome(string? value) => value is not null && IsAbsolute(ResolveHome(value, AnyHome));

    /// <summary>Returns a path of <see cref="IsHome"/> below a profile folder, with <c>\</c> as its separator, and any other path as it is.</summary>
    public static string ResolveHome(string path, string home) => IsHome(path) ? home.TrimEnd('\\') + path[1..].Replace('/', '\\') : path;

    /// <summary>Reports whether a value is a name that Windows keeps as it is.</summary>
    public static bool IsName(string value) => value.Length > 0
        && value[^1] is not (' ' or '.')
        && value[0] != ' '
        && !value.Any(static character => char.IsControl(character) || Reserved.Contains(character, StringComparison.Ordinal))
        && !IsDevice(value.Split('.')[0].TrimEnd(' '));

    /// <summary>Joins a directory and a name.</summary>
    public static string Join(string directory, string name) => directory + '\\' + name;

    /// <summary>
    /// Returns the directories above a path of <see cref="IsAbsolute"/>, from the root of the drive down. When each is checked in this order,
    /// nobody can replace the next one after the check of the one that holds it.
    /// </summary>
    public static IEnumerable<string> Parents(string path)
    {
        yield return path[..RootLength];
        for (var end = path.IndexOf('\\', RootLength, StringComparison.Ordinal); end > 0; end = path.IndexOf('\\', end + 1, StringComparison.Ordinal))
        {
            yield return path[..end];
        }
    }

    /// <summary>Returns the directory of a path of <see cref="IsAbsolute"/>.</summary>
    public static string Directory(string path) => path[..Math.Max(path.LastIndexOf('\\', StringComparison.Ordinal), RootLength)];

    /// <summary>Reports whether Windows opens a device for a name without its extension, whatever the directory.</summary>
    private static bool IsDevice(string stem) => stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
        || (stem.Length == 4
            && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && PortNumbers.Contains(stem[3], StringComparison.Ordinal));
}
