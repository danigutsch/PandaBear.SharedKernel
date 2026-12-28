namespace Aspire.Hosting;

/// <summary>Describes the value that a generated secret gets and whether a local run keeps it.</summary>
public sealed class GeneratedSecretOptions
{
    /// <summary>The shortest generated secret, in characters and in random bytes: 16 bytes are 128 bits.</summary>
    internal const int MinimumSize = 16;

    /// <summary>
    /// Gets or sets the length of a generated value of letters and digits, which needs no escaping in a URL or a connection string.
    /// At least 16; 32 by default. Not used when <see cref="RandomByteCount"/> is set.
    /// </summary>
    public int MinLength { get; set; } = 32;

    /// <summary>
    /// Gets or sets the number of cryptographically random bytes of the value, which is then their standard Base64 text (with
    /// <c>+</c>, <c>/</c> and <c>=</c>), so a consumer can bind a key of exactly that size, such as 32 bytes. At least 16.
    /// <see langword="null"/>, the default, generates letters and digits of <see cref="MinLength"/> instead.
    /// </summary>
    public int? RandomByteCount { get; set; }

    /// <summary>
    /// Gets or sets whether a local run saves the generated value to the user secrets of the AppHost and reads it from there in the
    /// next run. <see langword="null"/>, the default, saves it exactly when the AppHost keeps its state
    /// (<see cref="AppHostStorageExtensions.KeepsState"/>), so stored data stays readable.
    /// </summary>
    public bool? Persist { get; set; }

    /// <summary>Throws when an option is out of range.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="MinLength"/> or <see cref="RandomByteCount"/> is less than 16.</exception>
    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MinLength, MinimumSize);
        if (RandomByteCount is not null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(RandomByteCount.Value, MinimumSize, nameof(RandomByteCount));
        }
    }
}
