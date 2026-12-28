namespace SharedKernel.Cryptography;

/// <summary>The layout of a protected value: version, key id length, key id, nonce, ciphertext, tag.</summary>
internal static class SecretPayload
{
    /// <summary>The version byte of AES-256-GCM with a 12-byte nonce and a 16-byte tag. It is never 0x01, so a caller with an older layout that starts with 0x01 can tell the two apart by the first byte.</summary>
    public const byte Version = 0x02;

    /// <summary>The number of bytes before the key id: the version and the key id length.</summary>
    public const int PrefixLength = 2;

    /// <summary>The longest key id.</summary>
    public const int MaximumKeyIdLength = 32;

    /// <summary>The nonce length.</summary>
    public const int NonceLength = 12;

    /// <summary>The tag length.</summary>
    public const int TagLength = 16;

    /// <summary>The key length.</summary>
    public const int KeyLength = 32;

    /// <summary>Returns the length of a payload for a key id and a plaintext.</summary>
    /// <param name="keyIdLength">The key id length.</param>
    /// <param name="plaintextLength">The plaintext length.</param>
    public static int Length(int keyIdLength, int plaintextLength) => checked(PrefixLength + keyIdLength + NonceLength + plaintextLength + TagLength);

    /// <summary>Reads the header of a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="headerLength">The number of bytes before the nonce: the version, the key id length and the key id.</param>
    /// <returns><see langword="true"/> when the version is known and the payload is long enough for its key id, a nonce and a tag.</returns>
    public static bool TryReadHeader(ReadOnlySpan<byte> payload, out int headerLength)
    {
        headerLength = 0;
        if (payload.Length < PrefixLength || payload[0] != Version || payload[1] is 0 or > MaximumKeyIdLength)
        {
            return false;
        }

        headerLength = PrefixLength + payload[1];
        return payload.Length >= headerLength + NonceLength + TagLength;
    }

    /// <summary>Tells whether a key id has 1 to 32 characters of the letters, digits, dot, underscore and hyphen of ASCII.</summary>
    /// <param name="id">The key id.</param>
    public static bool IsKeyId(string? id)
        => id is { Length: > 0 and <= MaximumKeyIdLength } && !id.AsSpan().ContainsAnyExcept(KeyIdCharacters);

    private static readonly System.Buffers.SearchValues<char> KeyIdCharacters = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");
}
