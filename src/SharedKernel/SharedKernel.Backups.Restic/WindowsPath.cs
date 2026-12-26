namespace SharedKernel.Backups.Restic;

/// <summary>Checks Windows paths by their text, so that a declaration for Windows can be checked anywhere.</summary>
internal static class WindowsPath
{
    private const string Reserved = "<>:\"/|?*";

    /// <summary>Reports whether a value is an absolute path on a drive letter with plain segments, which needs no escape between quotes.</summary>
    public static bool IsAbsolute(string? value) => value is { Length: > 3 and <= 240 }
        && char.IsAsciiLetter(value[0])
        && value[1] == ':'
        && value[2] == '\\'
        && value[3..].Split('\\').All(IsName);

    /// <summary>Reports whether a value is a name that Windows keeps as it is.</summary>
    public static bool IsName(string value) => value.Length > 0
        && value[^1] is not (' ' or '.')
        && value[0] != ' '
        && !value.Any(static character => char.IsControl(character) || Reserved.Contains(character, StringComparison.Ordinal));

    /// <summary>Joins a directory and a name.</summary>
    public static string Join(string directory, string name) => directory + '\\' + name;

    /// <summary>Returns the directories above a path of <see cref="IsAbsolute"/>, up to the root of the drive.</summary>
    public static IEnumerable<string> Parents(string path)
    {
        for (var end = path.LastIndexOf('\\', StringComparison.Ordinal); end > 2; end = path.LastIndexOf('\\', end - 1, StringComparison.Ordinal))
        {
            yield return path[..end];
        }

        yield return path[..3];
    }

    /// <summary>Returns the directory of a path of <see cref="IsAbsolute"/>.</summary>
    public static string Directory(string path) => path[..path.LastIndexOf('\\', StringComparison.Ordinal)];
}
