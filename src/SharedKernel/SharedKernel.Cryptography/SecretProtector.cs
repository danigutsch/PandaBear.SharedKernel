using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;

namespace SharedKernel.Cryptography;

/// <summary>AES-256-GCM over a key ring for one purpose. The associated data is the payload header followed by the purpose, so neither the key id nor the purpose can be exchanged.</summary>
/// <param name="ring">The key ring.</param>
/// <param name="purpose">The purpose.</param>
/// <param name="nonces">The nonce source.</param>
internal sealed class SecretProtector(SecretKeyRing ring, string purpose, NonceSource nonces) : ISecretProtector
{
    private const string SelfCheckPurpose = "SharedKernel.Cryptography.SecretProtector.SelfCheck";
    private readonly byte[] purpose = Encoding.UTF8.GetBytes(purpose);

    /// <summary>Protects and unprotects a probe with every key of a ring.</summary>
    /// <param name="ring">The key ring.</param>
    /// <returns><see langword="true"/> when every key returns the probe.</returns>
    public static bool RoundTrips(SecretKeyRing ring)
    {
        var protector = new SecretProtector(ring, SelfCheckPurpose, RandomNumberGenerator.Fill);
        var probe = Encoding.UTF8.GetBytes(SelfCheckPurpose);
        return ring.Keys.All(key => protector.Unprotect(protector.Protect(probe, key)).AsSpan().SequenceEqual(probe));
    }

    /// <inheritdoc />
    public byte[] Protect(ReadOnlySpan<byte> plaintext) => Protect(plaintext, ring.Current);

    /// <inheritdoc />
    public byte[] Unprotect(ReadOnlySpan<byte> payload)
    {
        var key = Key(payload, out var headerLength);
        var cipherLength = payload.Length - headerLength - SecretPayload.NonceLength - SecretPayload.TagLength;
        var plaintext = new byte[cipherLength];
        try
        {
            using var aes = new AesGcm(key.Material, SecretPayload.TagLength);
            aes.Decrypt(
                payload.Slice(headerLength, SecretPayload.NonceLength),
                payload.Slice(headerLength + SecretPayload.NonceLength, cipherLength),
                payload[^SecretPayload.TagLength..],
                plaintext,
                AssociatedData(payload[..headerLength]));
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new SecretProtectionException();
        }
    }

    /// <inheritdoc />
    public byte[] Reprotect(ReadOnlySpan<byte> payload)
    {
        var plaintext = Unprotect(payload);
        try
        {
            return Protect(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <inheritdoc />
    public bool UsesCurrentKey(ReadOnlySpan<byte> payload) => ReferenceEquals(Key(payload, out _), ring.Current);

    /// <inheritdoc />
    public string ProtectText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            return Convert.ToBase64String(Protect(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <inheritdoc />
    public string UnprotectText(string payload)
    {
        var bytes = Unprotect(Decode(payload));
        try
        {
            return Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : throw new SecretProtectionException();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <inheritdoc />
    public string ReprotectText(string payload) => Convert.ToBase64String(Reprotect(Decode(payload)));

    /// <inheritdoc />
    public bool UsesCurrentKey(string payload) => UsesCurrentKey(Decode(payload));

    /// <summary>Protects bytes under one key of the ring.</summary>
    /// <param name="plaintext">The bytes to protect.</param>
    /// <param name="key">The key.</param>
    /// <returns>The binary payload.</returns>
    public byte[] Protect(ReadOnlySpan<byte> plaintext, SecretKey key)
    {
        ring.ThrowIfDisposed();
        var headerLength = SecretPayload.PrefixLength + key.Id.Length;
        var payload = new byte[SecretPayload.Length(key.Id.Length, plaintext.Length)];
        payload[0] = SecretPayload.Version;
        payload[1] = (byte)key.Id.Length;
        key.Id.CopyTo(payload, SecretPayload.PrefixLength);
        var nonce = payload.AsSpan(headerLength, SecretPayload.NonceLength);
        nonces(nonce);
        using var aes = new AesGcm(key.Material, SecretPayload.TagLength);
        aes.Encrypt(
            nonce,
            plaintext,
            payload.AsSpan(headerLength + SecretPayload.NonceLength, plaintext.Length),
            payload.AsSpan(^SecretPayload.TagLength..),
            AssociatedData(payload.AsSpan(0, headerLength)));
        return payload;
    }

    private static byte[] Decode(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var buffer = new byte[payload.Length];
        return Convert.TryFromBase64String(payload, buffer, out var written) ? buffer[..written] : throw new SecretProtectionException();
    }

    private SecretKey Key(ReadOnlySpan<byte> payload, out int headerLength)
        => SecretPayload.TryReadHeader(payload, out headerLength) && ring.Find(payload[SecretPayload.PrefixLength..headerLength]) is { } key
            ? key
            : throw new SecretProtectionException();

    private byte[] AssociatedData(ReadOnlySpan<byte> header)
    {
        var data = new byte[header.Length + purpose.Length];
        header.CopyTo(data);
        purpose.CopyTo(data, header.Length);
        return data;
    }
}
