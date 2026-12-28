namespace SharedKernel.Cryptography;

/// <summary>The key ring of secret protection: the key that protects new values and every key that stored values may still use.</summary>
public sealed class SecretProtectionOptions
{
    /// <summary>Gets or sets the id of the key that protects new values. It names one of <see cref="Keys"/>.</summary>
    public string CurrentKeyId { get; set; } = string.Empty;

    /// <summary>Gets the keys: the current one, and each older one for as long as a stored value was protected with it.</summary>
    public IList<SecretProtectionKey> Keys { get; } = [];
}
