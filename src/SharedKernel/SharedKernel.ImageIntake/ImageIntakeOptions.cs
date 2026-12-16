using SharedKernel.ImageProcessing;

namespace SharedKernel.ImageIntake;

/// <summary>The limits and policy of one kind of image upload.</summary>
public sealed record ImageIntakeOptions
{
    /// <summary>Gets the largest accepted upload in bytes.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public required long MaxBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    }

    /// <summary>
    /// Gets the largest content a non-seekable upload may hold in memory before it spools to a private temporary file. A seekable
    /// upload at position zero is read in place and never reaches this limit. Default one mebibyte, so concurrent slow requests do
    /// not each pin a large buffer.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int SpoolMemoryThresholdBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 1024 * 1024;

    /// <summary>Gets the largest width, height and pixel count an accepted image may state, checked from its header.</summary>
    public required ImageProcessingLimits DecodeLimits { get; init; }

    /// <summary>
    /// Gets a value that says whether AVIF is accepted. The sanitizer keeps the metadata of an AVIF, so allow it only when that is
    /// acceptable or when the application re-encodes the image afterwards. Default <see langword="false" />.
    /// </summary>
    public bool AllowAvif { get; init; }

    /// <summary>Gets a value that says whether animated images are refused with <see cref="ImageIntakeStatus.Animated" />. Default <see langword="false" />.</summary>
    public bool RejectAnimation { get; init; }

    /// <summary>Gets the optional callbacks for telemetry.</summary>
    public ImageIntakeHooks? Hooks { get; init; }
}
