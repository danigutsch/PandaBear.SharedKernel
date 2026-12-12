using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>A 64-byte AES-256-CBC plus HMAC-SHA256 key: the first 32 bytes encrypt, the last 32 authenticate. Disposing overwrites it.</summary>
public sealed class BitwardenKey : IDisposable
{
    /// <summary>The length of the key in bytes.</summary>
    public const int Length = 64;

    private readonly byte[] material;

    /// <summary>Copies the key material.</summary>
    /// <param name="bytes">Exactly 64 bytes.</param>
    /// <exception cref="ArgumentException">The material is not 64 bytes long.</exception>
    public BitwardenKey(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            throw new ArgumentException("A vault key is 64 bytes long.", nameof(bytes));
        }

        material = Allocate();
        bytes.CopyTo(material);
    }

    private BitwardenKey() => material = Allocate();

    /// <summary>Gets the AES key.</summary>
    public ReadOnlySpan<byte> Encryption => material.AsSpan(0, 32);

    /// <summary>Gets the HMAC key.</summary>
    public ReadOnlySpan<byte> Mac => material.AsSpan(32, 32);

    /// <summary>Gets all 64 bytes, for wrapping the key to another key.</summary>
    public ReadOnlySpan<byte> Bytes => material;

    /// <summary>Generates a random key.</summary>
    /// <returns>The key; the caller disposes it.</returns>
    public static BitwardenKey Generate()
    {
        var key = new BitwardenKey();
        RandomNumberGenerator.Fill(key.material);
        return key;
    }

    /// <inheritdoc />
    public void Dispose() => CryptographicOperations.ZeroMemory(material);

    /// <inheritdoc />
    public override string ToString() => "BitwardenKey(redacted)";

    private static byte[] Allocate() => GC.AllocateUninitializedArray<byte>(Length, pinned: true);
}
