using System.Text;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>
/// Stands in for age-keygen: <see cref="FakeKeys.Secret"/> belongs to <see cref="TestRecipients.First"/> and
/// <see cref="FakeKeys.Varied"/> to <see cref="TestRecipients.Second"/>. Any other text is not one identity.
/// </summary>
internal sealed class FakeAgeTool : IAgeTool
{
    /// <summary>Gets the identity buffers it was handed, so that a test can see them overwritten.</summary>
    public List<ReadOnlyMemory<byte>> Handed { get; } = [];

    /// <summary>Gets or sets what happens while an identity is read, such as another process that creates a file.</summary>
    public Action? WhileReading { get; set; }

    /// <inheritdoc />
    public Task<Result<AgeRecipient>> ReadRecipient(ReadOnlyMemory<byte> identity, CancellationToken cancellationToken)
    {
        Handed.Add(identity);
        WhileReading?.Invoke();
        string[] keys = [.. Encoding.UTF8.GetString(identity.Span).Split('\n').Select(static line => line.Trim()).Where(static line => line.StartsWith("AGE-", StringComparison.Ordinal))];
        return Task.FromResult(keys switch
        {
            [FakeKeys.Secret] => Result.Ok(TestRecipients.Recipient(TestRecipients.First)),
            [FakeKeys.Varied] => Result.Ok(TestRecipients.Recipient(TestRecipients.Second)),
            _ => Result.Error<AgeRecipient>("The text is not one identity."),
        });
    }

    /// <inheritdoc />
    public Task<Result<AgeRecipient>> GenerateIdentity(AgeIdentityRef destination, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<string>> Encrypt(AgeRecipientSet recipients, ReadOnlyMemory<byte> plaintext, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<Result<SecretBytes>> Decrypt(AgeIdentityRef identity, ReadOnlyMemory<byte> ciphertext, CancellationToken cancellationToken) => throw new NotSupportedException();
}
