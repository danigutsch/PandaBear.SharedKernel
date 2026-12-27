using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Workstation.Tool;

/// <summary>
/// Reads the declared SOPS files for a run of <see cref="WorkstationConverge"/>. It checks the recipients of every file, and decrypts only for an
/// apply.
/// </summary>
/// <param name="root">The absolute root of the encrypted files and of the rules for their recipients.</param>
/// <param name="identity">The path of the age identity file, or <see langword="null"/>.</param>
/// <param name="findSops">Finds the program that decrypts.</param>
internal sealed class DocumentReader(string root, string? identity, Func<ISopsTool> findSops)
{
    /// <summary>Returns the documents of the declared sections, with their content only for an apply.</summary>
    /// <param name="declared">The file and the member of each section.</param>
    /// <param name="apply">Whether to decrypt.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">A file, its rule, or the identity is refused, or a file changed. No message quotes a decrypted value.</exception>
    public async Task<ConvergeDocuments> Read(DocumentsDeclaration declared, bool apply, CancellationToken cancellationToken)
    {
        // WHY: The checks below refuse a link, and the user may name the root through one.
        var directory = FilePaths.ResolveLinks(root);
        var key = apply ? Identity() : null;
        var rules = await SecretsConfigurationFile.ReadTrusted(directory, cancellationToken).ConfigureAwait(false);
        Dictionary<string, VerifiedSopsDocument> files = new(StringComparer.Ordinal);
        foreach (var file in new[] { declared.PrivateFiles, declared.SshClient, declared.AuthorizedKeys }.OfType<DocumentDeclaration>().Select(static entry => entry.File).Distinct())
        {
            files.Add(file, await Verified(directory, file, rules, cancellationToken).ConfigureAwait(false));
        }

        Dictionary<string, SecretBytes> decrypted = new(StringComparer.Ordinal);
        try
        {
            if (key is not null)
            {
                await Decrypt(files, decrypted, key, cancellationToken).ConfigureAwait(false);
                await RequireUnchanged(directory, files, rules, cancellationToken).ConfigureAwait(false);
            }

            return Documents(declared, files, decrypted);
        }
        finally
        {
            foreach (var text in decrypted.Values)
            {
                text.Dispose();
            }
        }
    }

    private AgeIdentityRef Identity()
    {
        if (identity is null)
        {
            throw new InvalidOperationException("The documents must be decrypted. Name the age identity file with --identity.");
        }

        var key = AgeIdentityRef.Create(identity);
        return key.IsSuccess ? key.Value : throw new InvalidOperationException($"--identity: {key.ErrorDetails.Detail}");
    }

    private async Task Decrypt(
        Dictionary<string, VerifiedSopsDocument> files, Dictionary<string, SecretBytes> decrypted, AgeIdentityRef key, CancellationToken cancellationToken)
    {
        var sops = findSops();
        foreach (var (file, document) in files)
        {
            var text = await document.Decrypt(sops, key, cancellationToken).ConfigureAwait(false);
            decrypted.Add(file, text.IsSuccess ? text.Value : throw new InvalidOperationException($"{file}: {text.ErrorDetails.Detail}"));
        }
    }

    /// <summary>Refuses a file that no longer has the bytes that were decrypted, because the revision of the delivery names those.</summary>
    private static async Task RequireUnchanged(
        string directory, Dictionary<string, VerifiedSopsDocument> files, SopsCreationRuleSet rules, CancellationToken cancellationToken)
    {
        foreach (var (file, document) in files)
        {
            var again = await VerifiedSopsDocument.Read(directory, document.File, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
            if (again.IsFailure || !again.Value.Ciphertext.Span.SequenceEqual(document.Ciphertext.Span))
            {
                throw new InvalidOperationException($"{file}: The file changed while the documents were decrypted. Run the command again.");
            }
        }
    }

    private static async Task<VerifiedSopsDocument> Verified(string directory, string file, SopsCreationRuleSet rules, CancellationToken cancellationToken) =>
        Require(await VerifiedSopsDocument.Read(
            directory, Require(EncryptedFilePath.Create(file)), rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false));

    private static ConvergeDocuments Documents(
        DocumentsDeclaration declared, Dictionary<string, VerifiedSopsDocument> files, Dictionary<string, SecretBytes> decrypted)
    {
        List<ConvergeDocument> created = [];
        try
        {
            return new ConvergeDocuments
            {
                PrivateFiles = Create(declared.PrivateFiles),
                SshClient = Create(declared.SshClient),
                AuthorizedKeys = Create(declared.AuthorizedKeys),
            };
        }
        catch
        {
            created.ForEach(static document => document.Dispose());
            throw;
        }

        ConvergeDocument? Create(DocumentDeclaration? entry)
        {
            if (entry is null)
            {
                return null;
            }

            var revision = Convert.ToHexStringLower(SHA256.HashData(files[entry.File].Ciphertext.Span));
            var document = decrypted.TryGetValue(entry.File, out var text) ? new ConvergeDocument(revision, Content(entry, text)) : new ConvergeDocument(revision);
            created.Add(document);
            return document;
        }
    }

    private static ReadOnlySpan<byte> Content(DocumentDeclaration entry, SecretBytes text) => entry.Member is not { } member
        ? text.AsSpan()
        : Member(text.AsSpan(), member) is { } range
            ? text.AsSpan()[range]
            : throw new InvalidOperationException($"{entry.File}: The decrypted document has no member {member}.");

    /// <summary>Returns where the value of a top-level member is. The text is a JSON object with distinct names, which the decryption checked.</summary>
    private static Range? Member(ReadOnlySpan<byte> json, string name)
    {
        Utf8JsonReader reader = new(json);
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var isMember = reader.ValueTextEquals(name);
            reader.Read();
            var start = (int)reader.TokenStartIndex;
            reader.Skip();
            if (isMember)
            {
                return start..(int)reader.BytesConsumed;
            }
        }

        return null;
    }

    private static T Require<T>(Result<T> result)
        where T : notnull =>
        result.IsSuccess ? result.Value : throw new InvalidOperationException(result.ErrorDetails.Detail);
}
