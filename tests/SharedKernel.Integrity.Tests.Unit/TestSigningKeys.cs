namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Builds signing keys and tags for the tests.</summary>
internal static class TestSigningKeys
{
    /// <summary>Gets 32 bytes of key material that every test key shares.</summary>
    internal static readonly byte[] Material = Enumerable.Range(1, 32).Select(static value => (byte)value).ToArray();

    /// <summary>Creates a key with the shared material.</summary>
    /// <param name="keyId">The key identifier.</param>
    /// <returns>The key.</returns>
    internal static HmacSigningKey Create(string keyId)
    {
        HmacSigningKey.TryCreate(keyId, Material, out var key).ShouldBeTrue();
        return key!;
    }

    /// <summary>Signs one text field under a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="content">The text.</param>
    /// <returns>The lowercase hexadecimal tag.</returns>
    internal static string Sign(HmacSigningKey key, string content)
    {
        using var signer = FramedHash.HmacSha256(key);
        return signer.Append(content).FinishHex();
    }
}
