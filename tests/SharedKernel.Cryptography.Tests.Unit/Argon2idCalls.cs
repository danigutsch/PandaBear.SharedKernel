namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Calls Argon2id with the settings spelled out one by one, the way the specification lists them.</summary>
internal static class Argon2idCalls
{
    /// <summary>Derives a tag.</summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="iterations">The passes.</param>
    /// <param name="memoryKibibytes">The memory in KiB.</param>
    /// <param name="lanes">The lanes.</param>
    /// <param name="tagLength">The tag length.</param>
    /// <param name="limits">The bounds.</param>
    /// <param name="secret">The optional secret.</param>
    /// <param name="associatedData">The optional associated data.</param>
    internal static byte[] Derive(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, int iterations, int memoryKibibytes, int lanes, int tagLength, Argon2idLimits limits,
        ReadOnlySpan<byte> secret = default, ReadOnlySpan<byte> associatedData = default)
        => Argon2id.Derive(password, salt, new Argon2idParameters(iterations, memoryKibibytes, lanes, tagLength, limits), secret, associatedData);
}
