using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>
/// The <c>sops</c> operations that work without an editor. File paths are absolute (resolve a repository-relative
/// <see cref="EncryptedFilePath"/> with <see cref="EncryptedFilePath.ResolveUnder"/>). The identity is passed as the path
/// in <c>SOPS_AGE_KEY_FILE</c>, the only environment variable the child gets.
/// </summary>
public interface ISopsTool
{
    /// <summary>Encrypts <paramref name="plaintext"/> (a document in <paramref name="format"/>) to exactly <paramref name="recipients"/> and returns the encrypted document.</summary>
    /// <param name="format">The document format.</param>
    /// <param name="recipients">The recipients, passed as <c>--age</c>.</param>
    /// <param name="plaintext">The document, written to the tool's standard input.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    Task<Result<string>> Encrypt(SopsFormat format, AgeRecipientSet recipients, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken);

    /// <summary>Decrypts a whole file to its standard output. The caller disposes the result.</summary>
    /// <param name="absoluteFile">The encrypted file.</param>
    /// <param name="identity">The identity file.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    Task<Result<SecretBytes>> Decrypt(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken);

    /// <summary>Decrypts the single value that <paramref name="reference"/> names, under <paramref name="root"/>. The caller disposes the result.</summary>
    /// <param name="root">The absolute root directory of the reference's file.</param>
    /// <param name="reference">The value to extract.</param>
    /// <param name="identity">The identity file.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    Task<Result<SecretBytes>> DecryptValue(string root, SecretRef reference, AgeIdentityRef identity, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the file re-encrypted for exactly <paramref name="recipients"/> with the same data key, as <c>sops updatekeys</c>
    /// does: values keep their ciphertext and only the recipients' copies of the data key change. The provider works on the
    /// document it is given and never reads or writes the file. A recipient that is removed this way may already know the data key; <see cref="Rotate"/> replaces it.
    /// </summary>
    /// <param name="document">The encrypted document, as read from the file.</param>
    /// <param name="format">The document's format.</param>
    /// <param name="identity">An identity file that can decrypt the data key.</param>
    /// <param name="recipients">The recipients the new version is encrypted to.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The new encrypted document.</returns>
    Task<Result<string>> UpdateKeys(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, AgeRecipientSet recipients, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the file re-encrypted with a new data key for exactly <paramref name="recipients"/>, as <c>sops rotate</c> does.
    /// Every value gets new ciphertext, so a removed recipient's knowledge of the old data key is worthless for the new
    /// version. The provider works on the document it is given and never reads or writes the file.
    /// </summary>
    /// <param name="document">The encrypted document, as read from the file.</param>
    /// <param name="format">The document's format.</param>
    /// <param name="identity">An identity file that can decrypt the data key.</param>
    /// <param name="recipients">The recipients the new version is encrypted to.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The new encrypted document.</returns>
    Task<Result<string>> Rotate(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, AgeRecipientSet recipients, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the document with the value that <paramref name="reference"/>'s key path names set to <paramref name="value"/>, as <c>sops set</c> does: the key is
    /// created when it is missing, and the data key, the recipients and every other value keep their ciphertext. The value reaches sops only on its standard
    /// input, never in an argument, and the provider works on the document it is given and never reads or writes the file.
    /// </summary>
    /// <param name="document">The encrypted document, as read from the file.</param>
    /// <param name="format">The document's format.</param>
    /// <param name="identity">An identity file that can decrypt the data key.</param>
    /// <param name="reference">Names the key to set; its file part is not used.</param>
    /// <param name="value">The new text value, as UTF-8.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The new encrypted document.</returns>
    Task<Result<string>> SetValue(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, SecretRef reference, ReadOnlyMemory<byte> value, CancellationToken cancellationToken);

    /// <summary>
    /// Lets a person edit the decrypted document with <c>sops edit</c> on the caller's terminal and returns the new
    /// encrypted document, or the document as it was when nothing changed. The data key is kept. sops decrypts a copy of
    /// the file inside <see cref="SopsEditSession.PrivateDirectory"/> and removes its plaintext there; the adapter removes
    /// the copy. The provider works on the document it is given and never reads or writes the file.
    /// </summary>
    /// <param name="document">The encrypted document, as read from the file.</param>
    /// <param name="format">The document's format.</param>
    /// <param name="identity">An identity file that can decrypt the data key.</param>
    /// <param name="session">The editor, the private directory, and the terminal variables.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The encrypted document after the edit.</returns>
    Task<Result<string>> Edit(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, SopsEditSession session, CancellationToken cancellationToken);

    /// <summary>
    /// Tries to decrypt the file with the identity and discards the plaintext unread. Only a failure that sops attributes to the identity not matching
    /// any recipient is <see cref="SopsTrialOutcome.NoMatchingIdentity"/>; every other failure is <see cref="SopsTrialOutcome.Failed"/>.
    /// </summary>
    /// <param name="absoluteFile">The encrypted file.</param>
    /// <param name="identity">The identity file.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    Task<SopsTrial> TrialDecrypt(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken);

    /// <summary>Reads the key holders from the file's metadata without decrypting it.</summary>
    /// <param name="absoluteFile">The encrypted YAML or JSON file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<Result<SopsFileRecipients>> ListRecipients(string absoluteFile, CancellationToken cancellationToken);

    /// <summary>Checks that the file's key holders equal the rule's recipient set exactly, from its metadata.</summary>
    /// <param name="absoluteFile">The encrypted YAML or JSON file.</param>
    /// <param name="rule">The rule that applies to it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<Result<RecipientVerification>> VerifyRecipients(string absoluteFile, SopsCreationRule rule, CancellationToken cancellationToken);
}
