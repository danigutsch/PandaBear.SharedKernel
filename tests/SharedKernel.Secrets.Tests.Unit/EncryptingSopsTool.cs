using System.Text;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>An <see cref="ISopsTool"/> that encrypts to the requested recipients, and decrypts one value or whole documents.</summary>
internal sealed class EncryptingSopsTool : ISopsTool
{
    /// <summary>Gets the content of each encryption.</summary>
    public List<string> Plaintexts { get; } = [];

    /// <summary>Gets the requested values with the encrypted text they were read from.</summary>
    public List<(string Reference, string Document)> Values { get; } = [];

    /// <summary>Gets the decrypted values that this tool returned.</summary>
    public List<SecretBytes> Returned { get; } = [];

    /// <summary>Gets or sets the recipients that the output carries instead of the requested ones.</summary>
    public string[]? OtherRecipients { get; set; }

    /// <summary>Gets or sets what happens while an encryption runs.</summary>
    public Action Meanwhile { get; set; } = static () => { };

    /// <summary>Gets or sets what happens while a value is decrypted.</summary>
    public Action Decrypting { get; set; } = static () => { };

    /// <summary>Gets or sets the document that an encryption returns instead of one for the requested recipients.</summary>
    public string? Output { get; set; }

    /// <summary>Gets or sets the value that a decryption returns.</summary>
    public byte[] Value { get; set; } = "fixture value"u8.ToArray();

    /// <summary>Gets the plaintext of each document, by its encrypted text.</summary>
    public Dictionary<string, string> Documents { get; } = [];

    /// <summary>Gets the number of documents that were decrypted.</summary>
    public int Decryptions { get; private set; }

    /// <summary>Gets or sets the error of a failing call.</summary>
    public string Failure { get; set; } = "sops failed.";

    /// <summary>Gets or sets a value indicating whether every call fails.</summary>
    public bool IsFailing { get; set; }

    /// <inheritdoc />
    public async Task<Result<string>> Encrypt(SopsFormat format, AgeRecipientSet recipients, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken)
    {
        await Task.Yield();
        Plaintexts.Add(Encoding.UTF8.GetString(plaintext.Span));
        Meanwhile();
        return IsFailing
            ? Result.Error<string>(Failure)
            : Result.Ok(Output ?? SopsSamples.Json(OtherRecipients ?? [.. recipients.Recipients.Select(static recipient => recipient.Value)]) + new string('\n', Plaintexts.Count));
    }

    /// <inheritdoc />
    public async Task<Result<SecretBytes>> DecryptValue(string root, SecretRef reference, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        Values.Add((reference.ToString(), await File.ReadAllTextAsync(Path.Combine(root, reference.File.Value), cancellationToken)));
        if (IsFailing)
        {
            return Result.Error<SecretBytes>("sops failed.");
        }

        Decrypting();
        var value = SecretBytes.CopyOf(Value);
        Returned.Add(value);
        return Result.Ok(value);
    }

    /// <inheritdoc />
    public async Task<Result<SecretBytes>> Decrypt(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        var document = await File.ReadAllTextAsync(absoluteFile, cancellationToken);
        Decryptions++;
        return IsFailing ? Result.Error<SecretBytes>("sops failed.") : Result.Ok(SecretBytes.CopyOf(Encoding.UTF8.GetBytes(Documents[document])));
    }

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
