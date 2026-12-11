namespace SharedKernel.Cryptography;

/// <summary>The bounds inside which <see cref="Argon2id"/> accepts parameters, so that untrusted parameters cannot make the tool allocate without limit.</summary>
/// <param name="MaximumMemoryKibibytes">The largest memory size in KiB.</param>
/// <param name="MaximumIterations">The largest number of passes.</param>
/// <param name="MaximumLanes">The largest degree of parallelism.</param>
internal readonly record struct Argon2idLimits(int MaximumMemoryKibibytes, int MaximumIterations, int MaximumLanes)
{
    /// <summary>The longest tag in bytes.</summary>
    internal const int MaximumTagLength = 1024;

    /// <summary>The shortest salt in bytes that RFC 9106 allows.</summary>
    internal const int MinimumSaltLength = 8;

    /// <summary>The longest password, salt, secret or associated data that the implementation hashes, in bytes.</summary>
    internal const int MaximumInputLength = 1_048_576;

    /// <summary>The limits of the primitive: 1 GiB, 100 passes, 64 lanes.</summary>
    internal static Argon2idLimits Default { get; } = new(1_048_576, 100, 64);

    /// <summary>The ranges that Bitwarden clients accept for Argon2id: 16 MiB to 1 GiB, 2 to 10 passes, 1 to 16 lanes.</summary>
    internal static Argon2idLimits Bitwarden { get; } = new(1_048_576, 10, 16);
}
