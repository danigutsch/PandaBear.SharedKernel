using SharedKernel.Results;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>An <see cref="ISopsTool"/> that only decrypts files: it hands each file's path to <paramref name="decrypt"/> and records it with its content.</summary>
internal sealed class FakeSopsTool(Func<string, Result<SecretBytes>> decrypt) : ISopsTool
{
    /// <summary>Gets the paths it was asked to decrypt, in order.</summary>
    public List<string> Files { get; } = [];

    /// <summary>Gets the content of each file when it was asked to decrypt it.</summary>
    public List<byte[]> Contents { get; } = [];

    /// <inheritdoc />
    public async Task<Result<SecretBytes>> Decrypt(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        Files.Add(absoluteFile);
        Contents.Add(await File.ReadAllBytesAsync(absoluteFile, cancellationToken));
        return decrypt(absoluteFile);
    }

    /// <inheritdoc />
    public Task<Result<string>> Encrypt(SopsFormat format, AgeRecipientSet recipients, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<SecretBytes>> DecryptValue(string root, SecretRef reference, AgeIdentityRef identity, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> UpdateKeys(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, AgeRecipientSet recipients, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> Rotate(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, AgeRecipientSet recipients, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> SetValue(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, SecretRef reference, ReadOnlyMemory<byte> value, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> Edit(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, SopsEditSession session, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<SopsTrial> TrialDecrypt(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<SopsFileRecipients>> ListRecipients(string absoluteFile, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<RecipientVerification>> VerifyRecipients(string absoluteFile, SopsCreationRule rule, CancellationToken cancellationToken) => throw new NotSupportedException();
}
