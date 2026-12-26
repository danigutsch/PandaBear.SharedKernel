using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>
/// One snapshot of a repository's encrypted file whose recipients were checked against its creation rule. The check and
/// <see cref="Decrypt(ISopsTool, AgeIdentityRef, CancellationToken)"/> work on the same bytes, so a change of the file in between has no effect.
/// </summary>
public sealed class VerifiedSopsDocument
{
    /// <summary>The largest document that can be read: 16 MiB.</summary>
    public const int MaxBytes = SopsFileLimits.MaxBytes;

    private readonly byte[] _ciphertext;

    private VerifiedSopsDocument(EncryptedFilePath file, SopsFormat format, byte[] ciphertext)
    {
        File = file;
        Format = format;
        _ciphertext = ciphertext;
    }

    /// <summary>Gets the path the snapshot was read from, relative to the root.</summary>
    public EncryptedFilePath File { get; }

    /// <summary>Gets the document's format.</summary>
    public SopsFormat Format { get; }

    /// <summary>Gets the encrypted bytes that were checked.</summary>
    public ReadOnlyMemory<byte> Ciphertext => _ciphertext;

    /// <summary>
    /// Reads <paramref name="file"/> once and checks it against the rules in <see cref="SecretsConfigurationFile.RelativePath"/>
    /// under the same <paramref name="root"/>. This proves only that the file and the rule in that tree agree: whoever can
    /// change the file can change the rule with it, so a recipient added to both passes. For a tree that others can change,
    /// use the overload that takes the rules.
    /// </summary>
    /// <param name="root">The absolute repository root, which holds the configuration.</param>
    /// <param name="file">The encrypted YAML or JSON file, in the exact spelling of its name on disk.</param>
    /// <param name="maxBytes">The largest file accepted, from 1 to <see cref="MaxBytes"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The checked snapshot, or an error that names public recipients and setting names but no value of the document.</returns>
    /// <remarks><inheritdoc cref="Read(string, EncryptedFilePath, SopsCreationRuleSet, int, CancellationToken)" path="/remarks/node()"/></remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not an absolute path.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is out of range.</exception>
    /// <exception cref="PlatformNotSupportedException">The C library of a Linux system has no <c>statx</c>.</exception>
    /// <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">Matching a creation rule took longer than one second.</exception>
    public static async Task<Result<VerifiedSopsDocument>> Read(string root, EncryptedFilePath file, int maxBytes, CancellationToken cancellationToken)
    {
        CheckArguments(root, file, maxBytes);
        SopsCreationRuleSet rules;
        try
        {
            rules = await SecretsConfigurationFile.Read(root, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            return Result.Error<VerifiedSopsDocument>(exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Error<VerifiedSopsDocument>($"{SecretsConfigurationFile.RelativePath}: The file cannot be read.");
        }

        return await Read(root, file, rules, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads <paramref name="file"/> once and checks that its recipients are exactly those of the first of
    /// <paramref name="rules"/> that matches it. Take the rules from a source that whoever changes the file cannot change, for example
    /// with <see cref="SecretsConfigurationFile.Read"/> from a reviewed checkout; the configuration under <paramref name="root"/> is not read.
    /// Then a pass proves that the file's recipient labels are the ones the trusted rules require. Each recipient must
    /// have its own copy of the data key, and nothing in the document may be left in clear that SOPS encrypts by default. No
    /// symbolic link is followed, neither at the root nor below it, and only a regular file is read.
    /// </summary>
    /// <param name="root">The absolute root that <paramref name="file"/> is relative to.</param>
    /// <param name="file">The encrypted YAML or JSON file, in the exact spelling of its name on disk.</param>
    /// <param name="rules">The trusted creation rules.</param>
    /// <param name="maxBytes">The largest file accepted, from 1 to <see cref="MaxBytes"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The checked snapshot, or an error that names public recipients and setting names but no value of the document.</returns>
    /// <remarks>
    /// The check never proves who wrote the content: recipients are public, so anyone can encrypt a document to them. Nor are
    /// recipient labels proof of who can decrypt; see <see cref="RecipientVerification"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not an absolute path.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is out of range.</exception>
    /// <exception cref="PlatformNotSupportedException">The C library of a Linux system has no <c>statx</c>.</exception>
    /// <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">Matching a creation rule took longer than one second.</exception>
    public static async Task<Result<VerifiedSopsDocument>> Read(string root, EncryptedFilePath file, SopsCreationRuleSet rules, int maxBytes, CancellationToken cancellationToken)
    {
        CheckArguments(root, file, maxBytes);
        ArgumentNullException.ThrowIfNull(rules);
        return await Read(file, rules, async () => await SopsDocumentFile.Read(root, file.Value, maxBytes, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads and checks <paramref name="file"/> like <see cref="Read(string, EncryptedFilePath, SopsCreationRuleSet, int, CancellationToken)"/> for a
    /// caller that acts on the content. The recipients do not tell who wrote a document, so only the running account or root may be able to change
    /// the file or a directory above it, with the same rule as for <see cref="SecretsConfigurationFile.ReadTrusted"/>. The bytes come from the same
    /// open file that was checked.
    /// </summary>
    /// <param name="root">The absolute root that <paramref name="file"/> is relative to. Except on Windows, its path must not lead through a symbolic link.</param>
    /// <param name="file">The encrypted YAML or JSON file, in the exact spelling of its name on disk.</param>
    /// <param name="rules">The trusted creation rules, from <see cref="SecretsConfigurationFile.ReadTrusted"/>.</param>
    /// <param name="maxBytes">The largest file accepted, from 1 to <see cref="MaxBytes"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The checked snapshot, or an error that names what another account can change, or public recipients and setting names, but no value of the
    /// document.
    /// </returns>
    /// <remarks>On macOS the directories are checked by path, so an exchange between the check and the opening of the file is not excluded.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not an absolute path.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is out of range.</exception>
    /// <exception cref="PlatformNotSupportedException">The C library of a Linux system has no <c>statx</c>.</exception>
    /// <exception cref="System.Text.RegularExpressions.RegexMatchTimeoutException">Matching a creation rule took longer than one second.</exception>
    public static async Task<Result<VerifiedSopsDocument>> ReadTrusted(
        string root, EncryptedFilePath file, SopsCreationRuleSet rules, int maxBytes, CancellationToken cancellationToken)
    {
        CheckArguments(root, file, maxBytes);
        ArgumentNullException.ThrowIfNull(rules);
        try
        {
            return await Read(file, rules, async () => await SopsDocumentFile.ReadTrusted(root, file.Value, maxBytes, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            // WHY: The trusted read names the file in the message itself.
            return Result.Error<VerifiedSopsDocument>(exception.Message);
        }
    }

    /// <summary>
    /// Decrypts the snapshot of a JSON document, not the file. The plaintext must be an object in which no object repeats a member
    /// name, also not in another case, because readers disagree on which of two such names counts. A YAML document is
    /// refused without decrypting it, because its names cannot be checked.
    /// </summary>
    /// <param name="sops">The provider. It gets a private copy of the snapshot, which is removed afterwards.</param>
    /// <param name="identity">The identity file to decrypt with.</param>
    /// <param name="cancellationToken">Cancels the decryption.</param>
    /// <returns>The plaintext, which the caller disposes, or an error that never holds plaintext. Refused plaintext is overwritten.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The private copy cannot be written or removed. Plaintext is overwritten first.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the private copy is denied. Plaintext is overwritten first.</exception>
    public async Task<Result<SecretBytes>> Decrypt(ISopsTool sops, AgeIdentityRef identity, CancellationToken cancellationToken) =>
        await Decrypt(sops, identity, allowYamlWithUncheckedDuplicateNames: false, cancellationToken).ConfigureAwait(false);

    /// <summary>Decrypts the snapshot like <see cref="Decrypt(ISopsTool, AgeIdentityRef, CancellationToken)"/>, and a YAML document when the caller accepts that its names are not checked.</summary>
    /// <param name="sops">The provider. It gets a private copy of the snapshot, which is removed afterwards.</param>
    /// <param name="identity">The identity file to decrypt with.</param>
    /// <param name="allowYamlWithUncheckedDuplicateNames">
    /// Whether to return decrypted YAML although nothing checked it for repeated names; read it with a parser that refuses them.
    /// JSON is checked either way.
    /// </param>
    /// <param name="cancellationToken">Cancels the decryption.</param>
    /// <returns>The plaintext, which the caller disposes, or an error that never holds plaintext. Refused plaintext is overwritten.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The private copy cannot be written or removed. Plaintext is overwritten first.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the private copy is denied. Plaintext is overwritten first.</exception>
    public async Task<Result<SecretBytes>> Decrypt(ISopsTool sops, AgeIdentityRef identity, bool allowYamlWithUncheckedDuplicateNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sops);
        ArgumentNullException.ThrowIfNull(identity);
        if (Format != SopsFormat.Json && !allowYamlWithUncheckedDuplicateNames)
        {
            return Result.Error<SecretBytes>("A YAML document is not decrypted, because its names are not checked for duplicates, unless the caller allows it.");
        }

        var decrypted = await WithCopy(async (_, copy) => await sops.Decrypt(copy, identity, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        if (decrypted.IsFailure || Format != SopsFormat.Json || JsonMemberNames.Problem(decrypted.Value.AsSpan()) is not { } problem)
        {
            return decrypted;
        }

        decrypted.Value.Dispose();
        return Result.Error<SecretBytes>(problem);
    }

    /// <summary>Decrypts one value of the snapshot, not of the file.</summary>
    /// <param name="sops">The provider. It gets a private copy of the snapshot, which is removed afterwards.</param>
    /// <param name="reference">The value. Its file is ignored: the value comes from this snapshot.</param>
    /// <param name="identity">The identity file to decrypt with.</param>
    /// <param name="cancellationToken">Cancels the decryption.</param>
    internal async Task<Result<SecretBytes>> DecryptValue(ISopsTool sops, SecretRef reference, AgeIdentityRef identity, CancellationToken cancellationToken) =>
        await WithCopy(
            async (directory, copy) =>
            {
                var copied = SecretRef.Create($"{Path.GetFileName(copy)}#{reference.KeyPath}");
                return copied.IsFailure
                    ? Result.Error<SecretBytes>(copied.ErrorDetails.Detail)
                    : await sops.DecryptValue(directory, copied.Value, identity, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);

    private static void CheckArguments(string root, EncryptedFilePath file, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBytes, MaxBytes);
        if (!Path.IsPathFullyQualified(root))
        {
            throw new ArgumentException("The root must be an absolute path.", nameof(root));
        }
    }

    /// <summary>Decrypts with a private copy of the snapshot in a directory of its own.</summary>
    private async Task<Result<SecretBytes>> WithCopy(Func<string, string, Task<Result<SecretBytes>>> decrypt, CancellationToken cancellationToken)
    {
        // WHY: The directory is owner-only on Unix, and the copy holds only ciphertext, so its name needs no secrecy.
        var directory = Directory.CreateTempSubdirectory("sops-");
        SecretBytes? plaintext = null;
        try
        {
            Result<SecretBytes> decrypted;
            try
            {
                var copy = Path.Combine(directory.FullName, Format == SopsFormat.Json ? "document.sops.json" : "document.sops.yaml");
                await System.IO.File.WriteAllBytesAsync(copy, _ciphertext, cancellationToken).ConfigureAwait(false);
                decrypted = await decrypt(directory.FullName, copy).ConfigureAwait(false);
                plaintext = decrypted.IsSuccess ? decrypted.Value : null;
            }
            finally
            {
                directory.Delete(recursive: true);
            }

            return decrypted;
        }
        catch
        {
            // WHY: When the removal fails, the caller gets an exception and could not dispose the plaintext.
            plaintext?.Dispose();
            throw;
        }
    }

    private static async Task<Result<VerifiedSopsDocument>> Read(
        EncryptedFilePath file, SopsCreationRuleSet rules, Func<Task<(byte[] Ciphertext, string? Problem)>> read)
    {
        if (rules.FirstMatch(file) is not { } rule)
        {
            return Refused(file, "No creation rule matches this file.");
        }

        if (file.Format is not { } format)
        {
            return Refused(file, "Only YAML and JSON SOPS files have readable recipients.");
        }

        var (ciphertext, problem) = await read().ConfigureAwait(false);
        problem ??= RecipientLabels.Problem(ciphertext, format, rule);
        return problem is null ? Result.Ok(new VerifiedSopsDocument(file, format, ciphertext)) : Refused(file, problem);
    }

    private static Result<VerifiedSopsDocument> Refused(EncryptedFilePath file, string problem) => Result.Error<VerifiedSopsDocument>($"{file}: {problem}");
}
