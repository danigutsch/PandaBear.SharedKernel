namespace SharedKernel.Workstation;

/// <summary>Where the document of one section comes from: an encrypted file, or an item of the password vault.</summary>
/// <param name="file">The encrypted JSON file, whose name matches <c>*.sops.*</c>, relative to the root of the encrypted files, with <c>/</c> separators.</param>
/// <param name="member">
/// The name of the member of <paramref name="file"/> whose value is the document, or <see langword="null"/> when the whole file is. A <c>.</c>
/// always separates the names of nested members, at most 8, so a member whose own name has a <c>.</c> cannot be selected.
/// </param>
/// <param name="vaultItem">The exact name of the vault item whose note is the document, in place of <paramref name="file"/>.</param>
/// <param name="wholeItem">Whether the document is the whole vault item as the JSON text of the vault program, and not only its note.</param>
public sealed class DocumentDeclaration(string? file = null, string? member = null, string? vaultItem = null, bool wholeItem = false)
{
    /// <summary>The longest path of an encrypted file that SharedKernel.Secrets accepts.</summary>
    private const int MaxLength = 1024;

    /// <summary>The longest name of a vault item that SharedKernel.Secrets accepts.</summary>
    private const int MaxItemLength = 256;

    private const int MaxNames = 8;

    /// <summary>Gets the path of the encrypted file, or <see langword="null"/> for a vault item.</summary>
    public string? File { get; } = file;

    /// <summary>Gets the name of the member, with <c>.</c> between the names of nested members, or <see langword="null"/>.</summary>
    public string? Member { get; } = member;

    /// <summary>Gets the exact name of the vault item, or <see langword="null"/> for an encrypted file.</summary>
    public string? VaultItem { get; } = vaultItem;

    /// <summary>Gets a value indicating whether the document is the whole vault item, and not only its note.</summary>
    public bool WholeItem { get; } = wholeItem;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when (File is null) == (VaultItem is null) => "file must be set, or vaultItem, and not both.",
        { File: null } when Member is not null => "member applies only to file.",
        { VaultItem: null } when WholeItem => "wholeItem applies only to vaultItem.",
        { VaultItem: { } item } => IsItem(item) ? null : $"vaultItem must be one line of at most {MaxItemLength} characters without quotes and backslashes.",

        // WHY: Nothing checks the member names of a decrypted document in another format.
        _ when !DeclarationRules.IsRelativePath(File) || !File!.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !HasSopsName(File) =>
            "file must be the path of a JSON file whose name matches *.sops.*, relative, with / separators and without empty, . or .. segments.",
        _ when File.Length > MaxLength => $"file must have at most {MaxLength} characters.",
        _ when Member is not null && !IsMember(Member) => $"member must be 1 to {MaxNames} member names with . between them.",
        _ => null,
    };

    private static bool IsItem(string item) => DeclarationRules.IsText(item) && item.Length <= MaxItemLength && item.AsSpan().IndexOfAny('"', '\'', '\\') < 0;

    private static bool IsMember(string member) => member.Split('.') is { Length: <= MaxNames } names && names.All(DeclarationRules.IsText);

    /// <summary>Reports whether the file name has text before and after <c>.sops.</c>, which SharedKernel.Secrets requires of an encrypted file.</summary>
    private static bool HasSopsName(string file)
    {
        const string marker = ".sops.";
        var name = file[(file.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var index = name.IndexOf(marker, StringComparison.Ordinal);
        return index > 0 && index + marker.Length < name.Length;
    }
}
