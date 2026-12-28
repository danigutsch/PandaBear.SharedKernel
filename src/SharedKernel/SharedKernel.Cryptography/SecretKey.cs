namespace SharedKernel.Cryptography;

/// <summary>One decoded key of a ring.</summary>
/// <param name="id">The key id as the ASCII bytes that a payload carries.</param>
/// <param name="material">The 32 key bytes, which the ring owns and clears.</param>
internal sealed class SecretKey(byte[] id, byte[] material)
{
    /// <summary>Gets the key id as the ASCII bytes that a payload carries.</summary>
    public byte[] Id { get; } = id;

    /// <summary>Gets the 32 key bytes.</summary>
    public byte[] Material { get; } = material;
}
