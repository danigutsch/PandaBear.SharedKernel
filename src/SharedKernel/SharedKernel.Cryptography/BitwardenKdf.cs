namespace SharedKernel.Cryptography;

/// <summary>The key derivation settings of one account, as the server announces them or the declaration states them.</summary>
/// <param name="Argon2id"><see langword="true"/> for Argon2id, <see langword="false"/> for PBKDF2 with HMAC-SHA256.</param>
/// <param name="Iterations">The PBKDF2 iterations or the Argon2id passes.</param>
/// <param name="MemoryMebibytes">The Argon2id memory in MiB; 0 for PBKDF2.</param>
/// <param name="Parallelism">The Argon2id lanes; 0 for PBKDF2.</param>
internal readonly record struct BitwardenKdf(bool Argon2id, int Iterations, int MemoryMebibytes, int Parallelism)
{
    /// <summary>Gets the Bitwarden numeric identifier of the function: 0 for PBKDF2, 1 for Argon2id.</summary>
    internal int Type => Argon2id ? 1 : 0;

    /// <summary>Checks the settings against the ranges that the tool derives keys for. Runs before any derivation or allocation.</summary>
    /// <param name="maximumMemoryMebibytes">The declared ceiling for Argon2id memory.</param>
    /// <exception cref="InvalidDataException">A setting is outside its range.</exception>
    internal void Validate(int maximumMemoryMebibytes)
    {
        if (Argon2id)
        {
            if (Iterations is < 2 or > 10 || MemoryMebibytes < 16 || MemoryMebibytes > Math.Min(maximumMemoryMebibytes, 1024) || Parallelism is < 1 or > 16)
            {
                throw new InvalidDataException("The Argon2id settings are outside the supported ranges: 2 to 10 passes, 16 MiB up to the declared memory ceiling, 1 to 16 lanes.");
            }

            return;
        }

        if (Iterations is < 100_000 or > 2_000_000 || MemoryMebibytes != 0 || Parallelism != 0)
        {
            throw new InvalidDataException("The PBKDF2 settings are outside the supported range of 100,000 to 2,000,000 iterations.");
        }
    }
}
