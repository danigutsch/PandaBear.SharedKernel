namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Builds signing keys and tags for the tests.</summary>
internal static class TestSigningKeys
{
    /// <summary>Gets 32 bytes of key material that every test key shares.</summary>
    public static readonly byte[] Material = Enumerable.Range(1, 32).Select(static value => (byte)value).ToArray();

    /// <summary>Creates a key with the shared material.</summary>
    /// <param name="keyId">The key identifier.</param>
    /// <returns>The key.</returns>
    public static HmacSigningKey Create(string keyId)
    {
        return HmacSigningKey.TryCreate(keyId, Material, out var key)
            ? key
            : throw new InvalidOperationException($"The test key '{keyId}' could not be created.");
    }

    /// <summary>Signs one text field under a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="content">The text.</param>
    /// <returns>The lowercase hexadecimal tag.</returns>
    public static string Sign(HmacSigningKey key, string content)
    {
        using var signer = FramedHash.HmacSha256(key);
        return signer.Append(content).FinishHex();
    }
}
