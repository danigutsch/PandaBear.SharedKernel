namespace SharedKernel.Secrets;

/// <summary>What <see cref="SopsDocumentReplacement.Replace"/> encrypts, where, and for whom.</summary>
public sealed record ReplaceSettings
{
    /// <summary>Gets the encrypted JSON or YAML file, relative to the root. It is created when it does not exist.</summary>
    public required string File { get; init; }

    /// <summary>Gets the new content. The caller keeps the buffer and clears it.</summary>
    public required ReadOnlyMemory<byte> Plaintext { get; init; }

    /// <summary>
    /// Gets the content that decides whether the file is current, or <see langword="null"/> for <see cref="Plaintext"/>. Leave out what differs
    /// in every run, such as a time, so that an unchanged source keeps its file.
    /// </summary>
    public ReadOnlyMemory<byte>? ComparedContent { get; init; }

    /// <summary>
    /// Gets the absolute directory of the receipt that proves an unchanged file without decrypting it, and of the random key that every receipt
    /// in it is made with. A directory below the root or <see cref="RulesRoot"/> is refused. On Unix it is created with mode 0700, and one of
    /// another account or with access for others is refused. On Windows it keeps the access rules of its parent and is not checked: use one below the user profile.
    /// </summary>
    public required string StateDirectory { get; init; }

    /// <summary>Gets the file name of the receipt, one for each encrypted file. <c>.receipt-key</c> is the name of the key.</summary>
    public required string ReceiptName { get; init; }

    /// <summary>
    /// Gets the absolute root, neither empty nor relative, whose <see cref="SecretsConfigurationFile.RelativePath"/> holds the creation rules, or <see langword="null"/> for the
    /// root of the encrypted files. Use a checkout that whoever changes the encrypted files cannot change.
    /// </summary>
    public string? RulesRoot { get; init; }

    /// <summary>Gets the number of recipients that the rule must have, or <see langword="null"/> for any.</summary>
    public int? ExactRecipients { get; init; }

    /// <summary>Gets encrypted files whose rules, and whose recipients when they exist, must equal those of <see cref="File"/>.</summary>
    public IReadOnlyList<string> SameAudienceFiles { get; init; } = [];

    /// <summary>Gets a value indicating whether the file is written. Otherwise the outcome only tells what would happen.</summary>
    public bool Apply { get; init; }
}
