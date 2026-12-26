namespace SharedKernel.Android;

/// <summary>Checks names that reach the shell of a phone. They travel as one line of its input, so a line break would be a second value.</summary>
internal static class AndroidNames
{
    private const int MaxLength = 255;
    private const int MaxPathLength = 1024;

    /// <summary>Reports whether <paramref name="name"/> is an Android package name.</summary>
    public static bool IsPackage(string? name) =>
        name is { Length: > 0 and <= MaxLength }
        && char.IsAsciiLetter(name[0])
        && name.Contains('.', StringComparison.Ordinal)
        && name.Split('.').All(static part => part.Length > 0 && part.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_'));

    /// <summary>Reports whether <paramref name="path"/> is absolute, at least two levels deep, and free of <c>.</c>, <c>..</c> and control characters.</summary>
    public static bool IsDevicePath(string? path) =>
        path is { Length: > 0 and <= MaxPathLength }
        && path[0] == '/'
        && !path.Any(char.IsControl)
        && path.Split('/') is { Length: >= 3 } segments
        && segments.Skip(1).All(static segment => segment is not ("" or "." or ".."));
}
