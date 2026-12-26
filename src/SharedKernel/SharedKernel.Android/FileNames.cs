namespace SharedKernel.Android;

/// <summary>Checks names that become a part of a file name on this machine.</summary>
internal static class FileNames
{
    /// <summary>Reports whether <paramref name="name"/> holds 1 to 64 lowercase letters, digits or <c>-</c>, and does not start with <c>-</c>.</summary>
    public static bool IsSlug(string? name) =>
        name is { Length: > 0 and <= 64 } && name[0] != '-' && name.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
}
