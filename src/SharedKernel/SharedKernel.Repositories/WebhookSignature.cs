using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>Checks that a webhook delivery was signed with the shared secret. GitHub and Forgejo sign deliveries the same way.</summary>
/// <remarks>
/// The signature proves who sent the body, not when: a delivery can arrive again or late. See
/// <see href="https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries">validating webhook deliveries</see>.
/// </remarks>
public static class WebhookSignature
{
    /// <summary>The request header with the signature.</summary>
    public const string HeaderName = "X-Hub-Signature-256";

    private const string Prefix = "sha256=";

    /// <summary>Returns whether a signature belongs to a body, in a time that does not depend on how much of it matches.</summary>
    /// <param name="body">The bytes of the request body as received.</param>
    /// <param name="signature">The value of <see cref="HeaderName"/>, or <see langword="null"/> when the request has none.</param>
    /// <param name="secret">The secret that the webhook was created with.</param>
    /// <returns><see langword="true"/> when the signature is valid.</returns>
    /// <exception cref="ArgumentException"><paramref name="secret"/> is blank, so anyone could sign.</exception>
    public static bool IsValid(ReadOnlySpan<byte> body, string? signature, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        if (signature is null || signature.Length != Prefix.Length + (2 * SHA256.HashSizeInBytes) || !signature.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[SHA256.HashSizeInBytes];
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body, expected);
        return Convert.FromHexString(signature.AsSpan(Prefix.Length), actual, out _, out _) == System.Buffers.OperationStatus.Done
            && CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
