using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace SharedKernel.Integrity;

/// <summary>
/// A secret that the deployment holds and the database does not, with the identifier that a signed artifact records for it.
/// It keys HMAC-SHA-256, so an artifact that someone without the secret wrote or changed does not verify. The key material
/// never leaves this type and is never part of its text.
/// </summary>
public sealed class HmacSigningKey
{
    /// <summary>The fewest bytes of key material, the output size of HMAC-SHA-256.</summary>
    public const int MinKeyBytes = 32;

    /// <summary>The most characters of a key identifier.</summary>
    public const int MaxKeyIdLength = 64;

    private readonly byte[] material;

    private HmacSigningKey(string keyId, byte[] material)
    {
        KeyId = keyId;
        this.material = material;
    }

    /// <summary>Gets the identifier that a signed artifact records to name this key. It is not secret.</summary>
    public string KeyId
    {
        get;
    }

    /// <summary>Creates a key from its identifier and its secret material.</summary>
    /// <param name="keyId">One to 64 ASCII letters, digits, dots, hyphens or underscores.</param>
    /// <param name="material">At least 32 bytes; they are copied.</param>
    /// <param name="key">The key when the arguments are valid; otherwise <see langword="null" />.</param>
    /// <returns><see langword="true" /> when the identifier and the material are valid. A failure states neither value.</returns>
    public static bool TryCreate(string? keyId, ReadOnlySpan<byte> material, [NotNullWhen(true)] out HmacSigningKey? key)
    {
        if (keyId is not { Length: > 0 and <= MaxKeyIdLength } || !keyId.All(IsKeyIdCharacter) || material.Length < MinKeyBytes)
        {
            key = null;
            return false;
        }

        key = new HmacSigningKey(keyId, material.ToArray());
        return true;
    }

    /// <summary>Returns the type name and the key identifier, never the key material.</summary>
    /// <returns>The redacted text.</returns>
    public override string ToString() => $"{nameof(HmacSigningKey)} {KeyId} [redacted]";

    /// <summary>Starts an HMAC-SHA-256 computation under this key; the caller disposes it.</summary>
    internal IncrementalHash CreateAuthenticator() => IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, material);

    private static bool IsKeyIdCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_';
}
