namespace SharedKernel.Cryptography;

/// <summary>The cost and output settings of one Argon2id derivation.</summary>
/// <param name="Iterations">The number of passes, at least 1.</param>
/// <param name="MemoryKibibytes">The memory size in KiB, at least 8 times the lanes.</param>
/// <param name="Lanes">The degree of parallelism, at least 1.</param>
/// <param name="TagLength">The tag length in bytes, from 4 to 1024.</param>
/// <param name="Limits">The bounds that the settings must respect.</param>
internal readonly record struct Argon2idParameters(int Iterations, int MemoryKibibytes, int Lanes, int TagLength, Argon2idLimits Limits);
