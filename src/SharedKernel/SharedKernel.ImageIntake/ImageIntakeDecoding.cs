using System.Runtime.InteropServices;
using SharedKernel.ImageProcessing;
using SharedKernel.Results;
using SharedKernel.UploadSanitizing.Images;

namespace SharedKernel.ImageIntake;

/// <summary>The sanitizing and probing steps of the image intake, with the mapping of their failures to an intake status.</summary>
internal static class ImageIntakeDecoding
{
    /// <summary>Sanitizes the scanned upload under the limits of <paramref name="options"/>.</summary>
    internal static async Task<Result<SanitizedImage>> Sanitize(Stream upload, ImageIntakeOptions options, CancellationToken ct) =>
        await ImageSanitizer.Sanitize(upload, SanitizerOptions(options), ct).ConfigureAwait(false);

    /// <summary>Reads the size of the sanitized image within the decode limits, or returns <see langword="null"/> when it cannot be decoded.</summary>
    internal static ImageProbeResult? TryProbe(SanitizedImage image, ImageIntakeOptions options)
    {
        try
        {
            return Probe(image, options);
        }
        catch (ImageProcessingException)
        {
            return null;
        }
    }

    /// <summary>Maps the first sanitizer message to the status that describes it.</summary>
    internal static ImageIntakeStatus StatusOf(string? message) => message switch
    {
        ImageSanitizer.TooLargeMessage => ImageIntakeStatus.InvalidLength,
        ImageSanitizer.NotAnImageMessage => ImageIntakeStatus.NotAnImage,
        ImageSanitizer.AnimatedMessage => ImageIntakeStatus.Animated,
        ImageSanitizer.DimensionsTooLargeMessage => ImageIntakeStatus.DimensionsTooLarge,
        _ => ImageIntakeStatus.Malformed
    };

    private static ImageSanitizerOptions SanitizerOptions(ImageIntakeOptions options) => new()
    {
        MaxBytes = options.MaxBytes,
        MaxDimension = Math.Max(options.DecodeLimits.MaxWidth, options.DecodeLimits.MaxHeight),
        AllowAvif = options.AllowAvif,
        RejectAnimation = options.RejectAnimation,
    };

    private static ImageProbeResult Probe(SanitizedImage image, ImageIntakeOptions options)
    {
        // The probe needs a seekable stream; the sanitized bytes live in one array, so the stream reads them in place.
        using var stream = MemoryMarshal.TryGetArray(image.Bytes, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(image.Bytes.ToArray(), writable: false);
        return MagickImageProcessor.Probe(stream, options.DecodeLimits);
    }
}
