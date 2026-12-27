namespace SharedKernel.Workstation;

/// <summary>Where the decrypted document of one section comes from.</summary>
/// <param name="file">The encrypted JSON file, whose name matches <c>*.sops.*</c>, relative to the root of the encrypted files, with <c>/</c> separators.</param>
/// <param name="member">The name of the top-level member whose value is the document, or <see langword="null"/> when the whole file is.</param>
/// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
public sealed class DocumentDeclaration(string file, string? member = null)
{
    /// <summary>The longest path of an encrypted file that SharedKernel.Secrets accepts.</summary>
    private const int MaxLength = 1024;

    /// <summary>Gets the path of the encrypted file.</summary>
    public string File { get; } = file ?? throw new ArgumentNullException(nameof(file));

    /// <summary>Gets the name of the top-level member, or <see langword="null"/>.</summary>
    public string? Member { get; } = member;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: Nothing checks the member names of a decrypted document in another format.
        _ when !DeclarationRules.IsRelativePath(File) || !File.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !HasSopsName(File) =>
            "file must be the path of a JSON file whose name matches *.sops.*, relative, with / separators and without empty, . or .. segments.",
        _ when File.Length > MaxLength => $"file must have at most {MaxLength} characters.",
        _ when Member is not null && !DeclarationRules.IsText(Member) => "member must be the name of a top-level member.",
        _ => null,
    };

    /// <summary>Reports whether the file name has text before and after <c>.sops.</c>, which SharedKernel.Secrets requires of an encrypted file.</summary>
    private static bool HasSopsName(string file)
    {
        const string marker = ".sops.";
        var name = file[(file.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var index = name.IndexOf(marker, StringComparison.Ordinal);
        return index > 0 && index + marker.Length < name.Length;
    }
}
