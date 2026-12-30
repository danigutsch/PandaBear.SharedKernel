using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Workstation.Tool;

/// <summary>
/// Reads the declared SOPS files and vault items for a run of <see cref="WorkstationConverge"/>, or one of them. It checks the recipients of
/// every file, and decrypts files for a run only when it is an apply. It reads vault items for a plan too, because only their values can tell
/// whether they changed.
/// </summary>
/// <param name="root">The absolute root of the encrypted files and of the rules for their recipients, with its links resolved by the caller.</param>
/// <param name="identity">The path of the age identity file, or <see langword="null"/>.</param>
/// <param name="findSops">Finds the program that decrypts.</param>
/// <param name="openVault">Reads the configuration of the vault.</param>
internal sealed class DocumentReader(string root, string? identity, Func<ISopsTool> findSops, Func<CancellationToken, Task<VaultClient>> openVault)
{
    /// <summary>What a delivery of a vault item is recorded as. The vault program tells no version of an item.</summary>
    private const string VaultRevision = "vault";

    /// <summary>Returns the documents of the declared sections, those of files with their content only for an apply.</summary>
    /// <param name="declared">Where the document of each section is.</param>
    /// <param name="apply">Whether to decrypt files.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="VaultLockedException">The vault is locked.</exception>
    /// <exception cref="InvalidOperationException">A file, its rule, the identity, or a vault item is refused, or a file changed. No message quotes a value.</exception>
    public async Task<ConvergeDocuments> Read(DocumentsDeclaration declared, bool apply, CancellationToken cancellationToken) => await Read(
        [.. new[] { declared.PrivateFiles, declared.SshClient, declared.AuthorizedKeys, declared.GitCredentials }.OfType<DocumentDeclaration>()],
        apply,
        (files, contents) => Documents(declared, files, contents),
        cancellationToken).ConfigureAwait(false);

    /// <summary>Reads one document with the checks of an apply, and overwrites its text after <paramref name="parse"/>.</summary>
    /// <param name="declared">Where the document is.</param>
    /// <param name="parse">Reads the JSON text. Its messages must not quote it.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="VaultLockedException">The vault is locked.</exception>
    /// <exception cref="InvalidOperationException">The file, its rule, the identity, or the vault item is refused, or the file changed. No message quotes a value.</exception>
    public async Task<T> Read<T>(DocumentDeclaration declared, Func<ReadOnlySpan<byte>, T> parse, CancellationToken cancellationToken) =>
        await Read([declared], apply: true, (_, contents) => parse(Content(declared, contents[Source(declared)])), cancellationToken).ConfigureAwait(false);

    private async Task<T> Read<T>(
        DocumentDeclaration[] declared, bool apply, Func<Dictionary<string, VerifiedSopsDocument>, Dictionary<string, SecretBytes>, T> use, CancellationToken cancellationToken)
    {
        string[] names = [.. declared.Select(static entry => entry.File).OfType<string>().Distinct()];
        var key = apply && names.Length > 0 ? Identity() : null;
        Dictionary<string, VerifiedSopsDocument> files = new(StringComparer.Ordinal);
        var rules = names.Length > 0 ? await SecretsConfigurationFile.ReadTrusted(root, cancellationToken).ConfigureAwait(false) : null;
        foreach (var file in names)
        {
            files.Add(file, await Verified(file, rules!, cancellationToken).ConfigureAwait(false));
        }

        Dictionary<string, SecretBytes> contents = new(StringComparer.Ordinal);
        try
        {
            await ReadVault(declared, contents, cancellationToken).ConfigureAwait(false);
            if (key is not null)
            {
                await Decrypt(files, contents, key, cancellationToken).ConfigureAwait(false);
                await RequireUnchanged(files, rules!, cancellationToken).ConfigureAwait(false);
            }

            return use(files, contents);
        }
        finally
        {
            foreach (var text in contents.Values)
            {
                text.Dispose();
            }
        }
    }

    /// <summary>Reads each declared vault item once.</summary>
    private async Task ReadVault(DocumentDeclaration[] declared, Dictionary<string, SecretBytes> contents, CancellationToken cancellationToken)
    {
        VaultClient? vault = null;
        foreach (var entry in declared.Where(static entry => entry.VaultItem is not null).DistinctBy(Source))
        {
            vault ??= await openVault(cancellationToken).ConfigureAwait(false);
            contents.Add(Source(entry), await vault.ReadItem(entry.VaultItem!, entry.WholeItem, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>Names what is read once. No path of a file starts with <c>/</c>, so no item has the name of a file.</summary>
    private static string Source(DocumentDeclaration entry) => entry.File ?? $"/{(entry.WholeItem ? "item" : "note")}/{entry.VaultItem}";

    private AgeIdentityRef Identity()
    {
        if (identity is null)
        {
            throw new InvalidOperationException("The documents must be decrypted. Name the age identity file with --identity.");
        }

        var key = AgeIdentityRef.Create(identity);
        var problem = key.IsSuccess ? key.Value.AccessProblem() : key.ErrorDetails.Detail;
        return problem is null ? key.Value! : throw new InvalidOperationException($"--identity: {problem}");
    }

    private async Task Decrypt(
        Dictionary<string, VerifiedSopsDocument> files, Dictionary<string, SecretBytes> contents, AgeIdentityRef key, CancellationToken cancellationToken)
    {
        var sops = findSops();
        foreach (var (file, document) in files)
        {
            var text = await document.Decrypt(sops, key, cancellationToken).ConfigureAwait(false);
            contents.Add(file, text.IsSuccess ? text.Value : throw new InvalidOperationException($"{file}: {text.ErrorDetails.Detail}"));
        }
    }

    /// <summary>Refuses a file that no longer has the bytes that were decrypted, because the revision of the delivery names those.</summary>
    private async Task RequireUnchanged(
        Dictionary<string, VerifiedSopsDocument> files, SopsCreationRuleSet rules, CancellationToken cancellationToken)
    {
        foreach (var (file, document) in files)
        {
            var again = await VerifiedSopsDocument.ReadTrusted(root, document.File, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
            if (again.IsFailure)
            {
                throw new InvalidOperationException($"The check after the decryption failed: {again.ErrorDetails.Detail}");
            }

            if (!again.Value.Ciphertext.Span.SequenceEqual(document.Ciphertext.Span))
            {
                throw new InvalidOperationException($"{file}: The file changed while the documents were decrypted. Run the command again.");
            }
        }
    }

    private async Task<VerifiedSopsDocument> Verified(string file, SopsCreationRuleSet rules, CancellationToken cancellationToken) =>
        Require(await VerifiedSopsDocument.ReadTrusted(
            root, Require(EncryptedFilePath.Create(file)), rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false));

    private static ConvergeDocuments Documents(
        DocumentsDeclaration declared, Dictionary<string, VerifiedSopsDocument> files, Dictionary<string, SecretBytes> contents)
    {
        List<ConvergeDocument> created = [];
        try
        {
            return new ConvergeDocuments
            {
                PrivateFiles = Create(declared.PrivateFiles),
                SshClient = Create(declared.SshClient),
                AuthorizedKeys = Create(declared.AuthorizedKeys),
                GitCredentials = Create(declared.GitCredentials),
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

            var revision = entry.File is { } file ? Revision(files[file].Ciphertext.Span, entry.Member) : VaultRevision;
            var document = contents.TryGetValue(Source(entry), out var text) ? new ConvergeDocument(revision, Content(entry, text)) : new ConvergeDocument(revision);
            created.Add(document);
            return document;
        }
    }

    /// <summary>Names a delivery by the SHA-256 of the encrypted file, and by the member too when only that is delivered.</summary>
    private static string Revision(ReadOnlySpan<byte> ciphertext, string? member)
    {
        var file = SHA256.HashData(ciphertext);
        return Convert.ToHexStringLower(member is null ? file : SHA256.HashData([.. file, .. Encoding.UTF8.GetBytes(member)]));
    }

    private static ReadOnlySpan<byte> Content(DocumentDeclaration entry, SecretBytes text) => entry.Member is not { } member
        ? text.AsSpan()
        : Member(text.AsSpan(), member) is { } range
            ? text.AsSpan()[range]
            : throw new InvalidOperationException($"{entry.File}: The decrypted document has no member {member}.");

    /// <summary>
    /// Returns where the value at a path of member names with <c>.</c> between them is. The text is a JSON object, and no object in it repeats a
    /// name, which the decryption checked.
    /// </summary>
    private static Range? Member(ReadOnlySpan<byte> json, string path)
    {
        var (start, end) = (0, json.Length);
        foreach (var name in path.Split('.'))
        {
            if (Value(json[start..end], name) is not { } range)
            {
                return null;
            }

            (start, end) = (start + range.Start.Value, start + range.End.Value);
        }

        return start..end;
    }

    /// <summary>Returns where the value of a member is, or <see langword="null"/> when the text has none or is no object.</summary>
    private static Range? Value(ReadOnlySpan<byte> json, string name)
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
