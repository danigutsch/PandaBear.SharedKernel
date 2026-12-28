namespace SharedKernel.Cryptography;

/// <summary>One key of the secret protection key ring.</summary>
public sealed class SecretProtectionKey
{
    /// <summary>Gets or sets the key id that every payload protected with this key carries: 1 to 32 characters of <c>A-Z</c>, <c>a-z</c>, <c>0-9</c>, <c>.</c>, <c>_</c> and <c>-</c>. An id is never reused for another key.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the 32 key bytes as Base64.</summary>
    public string Key { get; set; } = string.Empty;
}
