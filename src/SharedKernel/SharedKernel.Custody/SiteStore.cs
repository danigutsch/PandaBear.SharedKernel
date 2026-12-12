using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Secrets;

namespace SharedKernel.Custody;

/// <summary>
/// Reads values from the site's encrypted files through the secrets library alone: the working tree's copy or the copy at a revision. Nothing is decrypted
/// until a caller asks for one key, no value reaches an argument list or output, and only ciphertext is ever written to disk.
/// </summary>
public sealed class SiteStore
{
    private static readonly TimeSpan ReplaceTimeout = TimeSpan.FromSeconds(10);
    private const int MaxCipherBytes = 16 * 1024 * 1024;
    private const string MissingKey = "not found";

    private readonly AgeIdentityRef? identity;
    private readonly SiteStoreTools tools;

    /// <summary>Creates the store over a directory.</summary>
    /// <param name="root">The directory that the encrypted files' relative paths start at.</param>
    /// <param name="identity">The age identity file, or <see langword="null"/> when none was supplied.</param>
    /// <param name="tools">The programs the store runs.</param>
    internal SiteStore(string root, AgeIdentityRef? identity, SiteStoreTools tools)
    {
        Root = root;
        this.identity = identity;
        this.tools = tools;
    }

    /// <summary>Gets the recipient policy that every file must satisfy before it is decrypted or written, or <see langword="null"/> when the site declares none.</summary>
    internal SitePolicy? Policy { get; init; }

    /// <summary>Gets the directory that the encrypted files' relative paths start at.</summary>
    internal string Root { get; }

    /// <summary>Reads one key of an encrypted file, or returns <see langword="null"/> when the file, its copy at the revision or the key does not exist.</summary>
    /// <exception cref="CustodyRefusalException">The file exists but cannot be read, or the identity or a program is missing.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public async Task<string?> Read(SecretRef reference, string? revision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (revision is not null)
        {
            return await ReadRevision(reference, revision, ct).ConfigureAwait(false);
        }

        var file = reference.File.ResolveUnder(Root);
        if (file.IsFailure)
        {
            throw new CustodyRefusalException("An encrypted file is outside the site store.");
        }

        return File.Exists(file.Value) ? await Decrypt(Root, reference, ct).ConfigureAwait(false) : null;
    }

    /// <summary>Checks, before anything irreversible happens, that a key can be written: the file exists, is under the store and can be decrypted with the identity.</summary>
    /// <exception cref="CustodyRefusalException">The key cannot be written.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public async Task Check(SecretRef reference, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var (path, sops, key) = Prepare(reference);
        await CheckPolicy(reference, path, ct).ConfigureAwait(false);
        var trial = await sops.TrialDecrypt(path, key, ct).ConfigureAwait(false);
        if (trial.Outcome != SopsTrialOutcome.Decrypted)
        {
            throw new CustodyRefusalException("The encrypted file to store into cannot be decrypted with the supplied identity.");
        }
    }

    /// <summary>Sets one key of an existing encrypted file; see <see cref="StoreMany"/>.</summary>
    /// <exception cref="CustodyRefusalException">The value could not be stored, or did not read back.</exception>
    public async Task Store(SecretRef reference, string value, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try
        {
            await StoreMany([(reference, bytes)], ct).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>
    /// Sets one or more keys of one existing encrypted file and keeps every other value, the data key and the recipients. The new version, with all keys set, replaces
    /// the file in one atomic step, and only while the file still holds the bytes that were read; it is flushed to disk, and every key is read back before the call
    /// returns. Nothing but ciphertext is ever written. The caller owns the value arrays.
    /// </summary>
    /// <exception cref="CustodyRefusalException">The values could not be stored, or did not read back.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    public async Task StoreMany(IReadOnlyList<(SecretRef Reference, byte[] Value)> entries, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var first = entries[0].Reference;
        if (entries.Any(entry => entry.Reference.File.Value != first.File.Value))
        {
            throw new CustodyRefusalException("The values of one mint go to the keys of a single encrypted file.");
        }

        var (path, sops, key) = Prepare(first);
        await CheckPolicy(first, path, ct).ConfigureAwait(false);
        var cipher = await BoundedReader.ReadFile(path, MaxCipherBytes, ct).ConfigureAwait(false) ?? throw new CustodyRefusalException("An encrypted file exceeds the supported size.");
        try
        {
            var document = cipher;
            foreach (var (reference, value) in entries)
            {
                var updated = await sops.SetValue(document, first.File.Format!.Value, key, reference, value, ct).ConfigureAwait(false);
                if (updated.IsFailure)
                {
                    throw new CustodyRefusalException("sops could not set the value in the encrypted file.");
                }

                document = Encoding.UTF8.GetBytes(updated.Value);
            }

            var final = Encoding.UTF8.GetString(document);
            await CheckUpdated(first, final, ct).ConfigureAwait(false);
            await EncryptedFileReplacement.Replace(path, cipher, final, ReplaceTimeout, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            throw new CustodyRefusalException("The encrypted file changed or could not be replaced; nothing was stored.", exception);
        }

        foreach (var (reference, value) in entries)
        {
            var stored = await Decrypt(Root, reference, ct).ConfigureAwait(false);
            if (!string.Equals(stored, Encoding.UTF8.GetString(value), StringComparison.Ordinal))
            {
                throw new CustodyRefusalException("The stored value did not read back from the encrypted file.");
            }
        }
    }

    private (string Path, ISopsTool Sops, AgeIdentityRef Identity) Prepare(SecretRef reference)
    {
        var file = reference.File.ResolveUnder(Root);
        if (file.IsFailure || reference.File.Format is null)
        {
            throw new CustodyRefusalException("An encrypted file is outside the site store or is not a YAML or JSON file.");
        }

        if (!File.Exists(file.Value))
        {
            throw new CustodyRefusalException("The encrypted file to store into does not exist; create it with the secrets tool first.");
        }

        return (file.Value, tools.OpenSops() ?? throw new CustodyRefusalException("The sops program was not found on the path."),
            identity ?? throw new CustodyRefusalException("Supply --credentials-identity, the age identity file of the site's encrypted files."));
    }

    private async Task<string?> ReadRevision(SecretRef reference, string revision, CancellationToken ct)
    {
        using var cipher = await StoreGit.ReadFile(tools, Root, reference.File.Value, revision, MaxCipherBytes, ct).ConfigureAwait(false);
        if (cipher is null)
        {
            return null;
        }

        var directory = Directory.CreateTempSubdirectory("site-store-");
        try
        {
            var copy = reference.File.ResolveUnder(directory.FullName).Value;
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            await File.WriteAllBytesAsync(copy, cipher.AsSpan().ToArray(), ct).ConfigureAwait(false);
            return await Decrypt(directory.FullName, reference, ct).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private async Task<string?> Decrypt(string directory, SecretRef reference, CancellationToken ct)
    {
        if (identity is null)
        {
            throw new CustodyRefusalException("Supply --credentials-identity, the age identity file of the site's encrypted files.");
        }

        await CheckPolicy(reference, reference.File.ResolveUnder(directory).Value, ct).ConfigureAwait(false);
        var sops = tools.OpenSops() ?? throw new CustodyRefusalException("The sops program was not found on the path.");
        var decrypted = await sops.DecryptValue(directory, reference, identity, ct).ConfigureAwait(false);
        if (decrypted.TryGetError(out var failure))
        {
            return failure.Detail?.Contains(MissingKey, StringComparison.Ordinal) == true
                ? null : throw new CustodyRefusalException("An encrypted file exists but cannot be decrypted with the supplied identity.");
        }

        using var bytes = decrypted.Value;
        return bytes.RevealUtf8();
    }

    private async Task CheckPolicy(SecretRef reference, string absoluteFile, CancellationToken ct)
    {
        if (Policy is not null)
        {
            await Policy.Check(reference.File.Value, absoluteFile, ct).ConfigureAwait(false);
        }
    }

    private async Task CheckUpdated(SecretRef reference, string updated, CancellationToken ct)
    {
        if (Policy is null)
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("site-store-");
        try
        {
            var copy = reference.File.ResolveUnder(directory.FullName).Value;
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            await File.WriteAllTextAsync(copy, updated, ct).ConfigureAwait(false);
            await Policy.Check(reference.File.Value, copy, ct).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
