using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography;

/// <summary>Creates purpose-bound protectors over the key ring of <see cref="SecretProtectionOptions"/>. It owns the decoded key bytes and clears them when it is disposed.</summary>
public sealed class SecretProtectorProvider : ISecretProtectorProvider, IDisposable
{
    private readonly SecretKeyRing ring;
    private readonly NonceSource nonces;

    /// <summary>Creates the provider and decodes the key ring.</summary>
    /// <param name="options">The key ring.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="OptionsValidationException">A key id is invalid or repeated, a key is not 32 bytes as Base64, or the current key id names no key. The message never holds key text.</exception>
    public SecretProtectorProvider(IOptions<SecretProtectionOptions> options)
        : this(options, RandomNumberGenerator.Fill)
    {
    }

    /// <summary>Creates the provider with a nonce source, so that a test can pin the bytes of a payload.</summary>
    /// <param name="options">The key ring.</param>
    /// <param name="nonces">The nonce source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="OptionsValidationException">A key id is invalid or repeated, a key is not 32 bytes as Base64, or the current key id names no key.</exception>
    internal SecretProtectorProvider(IOptions<SecretProtectionOptions> options, NonceSource nonces)
    {
        ArgumentNullException.ThrowIfNull(options);
        ring = SecretKeyRing.TryCreate(options.Value, out var failure)
            ?? throw new OptionsValidationException(Options.DefaultName, typeof(SecretProtectionOptions), [failure]);
        this.nonces = nonces;
    }

    /// <inheritdoc />
    public ISecretProtector CreateProtector(string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        return new SecretProtector(ring, purpose, nonces);
    }

    /// <inheritdoc />
    public void Dispose() => ring.Dispose();
}
