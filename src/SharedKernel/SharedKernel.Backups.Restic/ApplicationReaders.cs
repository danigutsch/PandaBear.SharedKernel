namespace SharedKernel.Backups.Restic;

/// <summary>The names that <see cref="RestoreProofDeclaration.Reader"/> can have, and what they need of the path.</summary>
internal static class ApplicationReaders
{
    /// <summary>The reader of the package sources of NuGet.</summary>
    public const string NuGetSources = "nuget-sources";
    /// <summary>The reader of the directories of zoxide.</summary>
    public const string Zoxide = "zoxide";
    /// <summary>The reader of the permissions of a Flatpak application, whose ID is the name of the file.</summary>
    public const string FlatpakOverride = "flatpak-override";

    /// <summary>The longest name of 255 bytes less the 38 that <see cref="IO.SecureFile"/> adds to it while it writes the copy.</summary>
    private const int MaxApplicationIdLength = 217;

    /// <summary>Reports whether a value is the name of a reader.</summary>
    public static bool IsName(string name) => name is NuGetSources or Zoxide or FlatpakOverride;

    /// <summary>
    /// Reports whether the last segment of a path is an application ID: at least three identifiers with dots between them, of which the last can
    /// hold <c>-</c> too, and at most 217 characters.
    /// </summary>
    public static bool IsApplicationId(string path)
    {
        var name = path[(path.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var elements = name.Split('.');
        return name.Length <= MaxApplicationIdLength
            && elements.Length >= 3
            && elements[..^1].All(IsIdentifier)
            && !elements[^1].StartsWith('-', StringComparison.Ordinal)
            && IsIdentifier(elements[^1].Replace('-', '_'));
    }

    /// <summary>Reports whether a value has only ASCII letters, digits, and <c>_</c>, and does not start with a digit.</summary>
    public static bool IsIdentifier(string value) =>
        value.Length > 0
        && !char.IsAsciiDigit(value[0])
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_');
}
