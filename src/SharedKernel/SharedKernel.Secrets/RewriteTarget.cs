using System.Text;

namespace SharedKernel.Secrets;

/// <summary>An encrypted file that an operation rewrites: its rule, the bytes it was read with, and how its labels compare with the rule.</summary>
internal sealed class RewriteTarget
{
    private RewriteTarget(EncryptedFilePath path, string absolutePath, SopsFormat format, SopsCreationRule rule, byte[] bytes, RecipientVerification verification, TimeSpan readTimeout)
    {
        ReadTimeout = readTimeout;
        Path = path;
        AbsolutePath = absolutePath;
        Format = format;
        Rule = rule;
        Bytes = bytes;
        Verification = verification;
    }

    /// <summary>Gets the path relative to the root.</summary>
    public EncryptedFilePath Path { get; }

    /// <summary>Gets the absolute path.</summary>
    public string AbsolutePath { get; }

    /// <summary>Gets the format of the document.</summary>
    public SopsFormat Format { get; }

    /// <summary>Gets the creation rule that matches the file.</summary>
    public SopsCreationRule Rule { get; }

    /// <summary>Gets the bytes that the file held when it was read.</summary>
    public byte[] Bytes { get; }

    /// <summary>Gets how the key holders of the file compare with the rule.</summary>
    public RecipientVerification Verification { get; }

    /// <summary>Gets the time limit of one read of the file.</summary>
    public TimeSpan ReadTimeout { get; }

    /// <summary>Reads <paramref name="file"/> under <paramref name="root"/> with the rule that matches it.</summary>
    /// <exception cref="InvalidOperationException">The path is invalid, no rule matches, the file is not YAML or JSON, does not exist, or cannot be read as a SOPS document.</exception>
    public static async Task<RewriteTarget> Read(string root, SecretsPrograms programs, string file, CancellationToken cancellationToken)
    {
        var rules = await SecretsConfigurationFile.Read(root, cancellationToken).ConfigureAwait(false);
        var created = EncryptedFilePath.Create(file);
        var path = created.IsSuccess ? created.Value : throw new InvalidOperationException(created.ErrorDetails?.Detail ?? "The file path is invalid.");
        var rule = rules.FirstMatch(path) ?? throw new InvalidOperationException("No creation rule matches this file.");
        var format = path.Format ?? throw new InvalidOperationException("Only YAML and JSON SOPS files can be rewritten.");
        var resolved = path.ResolveUnder(root);
        var absolute = resolved.IsSuccess ? resolved.Value : throw new InvalidOperationException(resolved.ErrorDetails?.Detail ?? "The file path cannot be resolved under the root.");
        if (!File.Exists(absolute))
        {
            throw new InvalidOperationException($"{path}: the file does not exist.");
        }

        var (bytes, problem) = await GuardedFileReader.Read(absolute, SopsFileLimits.MaxBytes, programs.FileReadTimeout, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            throw new InvalidOperationException($"{path}: {problem}");
        }

        var holders = SopsMetadataReader.Read(Encoding.UTF8.GetString(bytes), format);
        return holders.IsSuccess
            ? new RewriteTarget(path, absolute, format, rule, bytes, RecipientVerification.Compare(holders.Value, rule), programs.FileReadTimeout)
            : throw new InvalidOperationException($"{path}: {holders.ErrorDetails?.Detail}");
    }

    /// <summary>Refuses a file whose metadata weakens its encryption, because sops keeps that in every new version.</summary>
    /// <exception cref="InvalidOperationException">The file is weakened.</exception>
    public void RefuseWeakened()
    {
        if (Verification.Concerns.Count > 0)
        {
            throw new InvalidOperationException($"{Path}: weakened ({string.Join("; ", Verification.Concerns)}); sops keeps that in every new version. Decrypt it and encrypt it again.");
        }
    }

    /// <summary>Checks that <paramref name="document"/> carries exactly the rule's recipients with nothing weakened, then replaces the file.</summary>
    /// <exception cref="InvalidOperationException">The new version does not carry exactly the recipients of the rule, or the file changed since it was read.</exception>
    public async Task Replace(string document, CancellationToken cancellationToken)
    {
        var holders = SopsMetadataReader.Read(document, Format);
        if (holders.IsFailure || !RecipientVerification.Compare(holders.Value, Rule).IsExact)
        {
            throw new InvalidOperationException($"{Path}: the new version does not carry exactly the rule's recipients with nothing weakened; nothing was written.");
        }

        await EncryptedFileReplacement.Replace(AbsolutePath, Bytes, document, ReadTimeout, cancellationToken).ConfigureAwait(false);
    }
}
