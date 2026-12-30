namespace SharedKernel.Workstation;

/// <summary>The fonts below the home directory that Windows offers to the programs of the account.</summary>
/// <param name="files">The TrueType files, relative to the home directory and with <c>/</c> separators, at least one.</param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class FontsDeclaration(IReadOnlyList<string> files)
{
    private const string Extension = ".ttf";

    /// <summary>Gets the TrueType files, relative to the home directory.</summary>
    public IReadOnlyList<string> Files { get; } = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => Files.Count == 0
        ? "files must name at least one font."
        : DeclarationRules.Entries(Files, "files", $"the path of a {Extension} file below the home directory", IsFont) ?? RepeatedName();

    /// <summary>Returns the name of the entry in the registry of Windows, which has one for each file name.</summary>
    internal static string EntryName(string file) => $"{Path.GetFileNameWithoutExtension(file)} (TrueType)";

    private static bool IsFont(string file) => DeclarationRules.IsRelativePath(file) && file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    private string? RepeatedName()
    {
        var repeated = Files.CountBy(EntryName, StringComparer.OrdinalIgnoreCase).FirstOrDefault(static name => name.Value > 1).Key;
        return repeated is null ? null : $"files has two files for the entry {repeated}.";
    }
}
