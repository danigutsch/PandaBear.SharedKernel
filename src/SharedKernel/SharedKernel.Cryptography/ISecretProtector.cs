namespace SharedKernel.Cryptography;

/// <summary>Protects values that are stored for good, such as a database column, with AES-256-GCM under the current key of a key ring, bound to one purpose.</summary>
public interface ISecretProtector
{
    /// <summary>Protects bytes under the current key with a fresh random nonce.</summary>
    /// <param name="plaintext">The bytes to protect.</param>
    /// <returns>The binary payload.</returns>
    byte[] Protect(ReadOnlySpan<byte> plaintext);

    /// <summary>Unprotects a binary payload with the key that it names.</summary>
    /// <param name="payload">The binary payload.</param>
    /// <returns>The plaintext bytes; the caller clears them.</returns>
    /// <exception cref="SecretProtectionException">The payload is malformed, truncated or altered, names an unknown key, or was protected for another purpose.</exception>
    byte[] Unprotect(ReadOnlySpan<byte> payload);

    /// <summary>Protects a binary payload again under the current key with a fresh nonce, after it has been unprotected with the key that it names.</summary>
    /// <param name="payload">The binary payload.</param>
    /// <returns>The new binary payload.</returns>
    /// <exception cref="SecretProtectionException">The payload is malformed, truncated or altered, names an unknown key, or was protected for another purpose.</exception>
    byte[] Reprotect(ReadOnlySpan<byte> payload);

    /// <summary>Tells whether a binary payload names the current key. It reads the header only and does not authenticate the payload.</summary>
    /// <remarks>
    /// The answer is about the key ID in the header and nothing else. <see langword="true"/> does not mean that the payload can be read: an altered
    /// payload, a payload for another purpose and a payload protected under another key with the same ID all answer <see langword="true"/>, and only
    /// <see cref="Unprotect"/> or <see cref="Reprotect"/> refuses them. Use the answer to choose which stored values to protect again, never to
    /// decide that a value is intact or trusted.
    /// </remarks>
    /// <param name="payload">The binary payload.</param>
    /// <returns><see langword="true"/> when the payload names the current key; <see langword="false"/> when it names an older key of the ring and should be protected again.</returns>
    /// <exception cref="SecretProtectionException">The payload is malformed or truncated, or names an unknown key.</exception>
    bool UsesCurrentKey(ReadOnlySpan<byte> payload);

    /// <summary>Protects text as UTF-8 and returns the payload as Base64, for a text column.</summary>
    /// <param name="text">The text to protect.</param>
    /// <returns>The Base64 payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    string ProtectText(string text);

    /// <summary>Unprotects a Base64 payload that holds UTF-8 text.</summary>
    /// <param name="payload">The Base64 payload.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="SecretProtectionException">The payload is not Base64, is malformed, truncated or altered, names an unknown key, was protected for another purpose, or does not hold UTF-8.</exception>
    string UnprotectText(string payload);

    /// <summary>Protects a Base64 payload again under the current key with a fresh nonce.</summary>
    /// <param name="payload">The Base64 payload.</param>
    /// <returns>The new Base64 payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="SecretProtectionException">The payload is not Base64, is malformed, truncated or altered, names an unknown key, or was protected for another purpose.</exception>
    string ReprotectText(string payload);

    /// <summary>Tells whether a Base64 payload names the current key. It reads the header only and does not authenticate the payload.</summary>
    /// <remarks>
    /// The answer is about the key ID in the header and nothing else. <see langword="true"/> does not mean that the payload can be read: an altered
    /// payload, a payload for another purpose and a payload protected under another key with the same ID all answer <see langword="true"/>, and only
    /// <see cref="UnprotectText"/> or <see cref="ReprotectText"/> refuses them. Use the answer to choose which stored values to protect again, never
    /// to decide that a value is intact or trusted.
    /// </remarks>
    /// <param name="payload">The Base64 payload.</param>
    /// <returns><see langword="true"/> when the payload names the current key; <see langword="false"/> when it names an older key of the ring and should be protected again.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="SecretProtectionException">The payload is not Base64, is malformed or truncated, or names an unknown key.</exception>
    bool UsesCurrentKey(string payload);
}
