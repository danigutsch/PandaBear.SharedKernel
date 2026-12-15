using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using SharedKernel.ImageIntake;
using SharedKernel.ImageProcessing;
using SharedKernel.MalwareScanning;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>
/// Turns an uploaded image into a Branding logo: restricts the declared type to PNG, JPEG and WebP, runs the shared
/// <see cref="ImageUploadIntake"/> (size bound, malware scan of the raw bytes, then structure and animation check and type match),
/// and re-encodes the accepted image so metadata is stripped and dimensions and bytes are bounded.
/// </summary>
/// <param name="scanner">The malware scanner.</param>
/// <param name="options">The upload bounds.</param>
/// <param name="logger">The logger.</param>
public sealed partial class BrandingLogoIntake(IMalwareScanner scanner, BrandingLogoIntakeOptions options, ILogger<BrandingLogoIntake> logger) : IBrandingLogoIntake
{
    private const string InvalidUploadDetail = "Logo upload is invalid.";
    private const string ScannerUnavailableDetail = "Logo upload scanner is unavailable.";
    private const string ContentField = "Content";
    private const string MismatchDetail = "Logo content does not match its declared image type.";
    private const string UndecodableDetail = "Logo could not be decoded or exceeds the allowed image dimensions.";

    private readonly ImageProcessingLimits uploadLimits = new(
        options.MaxUploadEdgePixels,
        options.MaxUploadEdgePixels,
        options.MaxUploadPixelCount);

    private readonly ImageIntakeOptions intakeOptions = new()
    {
        MaxBytes = options.MaxUploadBytes,
        SpoolMemoryThresholdBytes = options.SpoolMemoryThresholdBytes,
        DecodeLimits = new ImageProcessingLimits(options.MaxUploadEdgePixels, options.MaxUploadEdgePixels, options.MaxUploadPixelCount),
        RejectAnimation = true,
        Hooks = new ImageIntakeHooks { ScannerFailed = exception => LogScannerFailure(logger, exception.GetType().Name) }
    };

    private static readonly IReadOnlyList<ImageVariantRequest> Variants =
    [
        Variant(512, 90), Variant(512, 75), Variant(512, 60), Variant(384, 60), Variant(256, 60), Variant(192, 50), Variant(128, 50)
    ];

    /// <summary>Validates, scans, decodes, and re-encodes an uploaded logo; animated images are refused.</summary>
    /// <param name="content">The upload body.</param>
    /// <param name="declaredContentType">
    /// The declared <c>Content-Type</c>. It is parsed as a media type: the type and subtype are compared case-insensitively with
    /// <c>image/png</c>, <c>image/jpeg</c> and <c>image/webp</c> and parameters such as <c>charset</c> are ignored. A missing,
    /// empty, malformed or list-valued (comma separated) value, or any other type, is refused with a <c>ContentType</c> error.
    /// The declared type is only a claim; the file signature must still match it.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The content-addressed logo, or the reason the upload was refused.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public async ValueTask<Result<BrandingLogo>> Process(Stream content, string? declaredContentType, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (!IsAllowedType(declaredContentType))
        {
            return Result.Invalid<BrandingLogo>(InvalidUploadDetail, "ContentType", "Logo must be a PNG, JPEG or WebP image.");
        }

        var intake = await ImageUploadIntake.Process(content, declaredContentType, scanner, intakeOptions, ct).ConfigureAwait(false);
        return intake.Status switch
        {
            ImageIntakeStatus.Accepted => Reencode(intake.Image!.Bytes, ct),
            ImageIntakeStatus.InvalidLength => Result.Invalid<BrandingLogo>(
                InvalidUploadDetail,
                ContentField,
                $"Logo must be between 1 and {options.MaxUploadBytes} bytes."),
            ImageIntakeStatus.UnsupportedDeclaredType => Result.Invalid<BrandingLogo>(
                InvalidUploadDetail,
                "ContentType",
                "Logo must be a PNG, JPEG or WebP image."),
            ImageIntakeStatus.ScanRejected => Result.Invalid<BrandingLogo>(InvalidUploadDetail, ContentField, "Logo did not pass security scanning."),
            ImageIntakeStatus.ScannerUnavailable => Result.Unavailable<BrandingLogo>(ScannerUnavailableDetail),
            ImageIntakeStatus.NotAnImage or ImageIntakeStatus.TypeMismatch => Result.Invalid<BrandingLogo>(
                InvalidUploadDetail,
                ContentField,
                MismatchDetail),
            ImageIntakeStatus.Animated => Result.Invalid<BrandingLogo>(
                InvalidUploadDetail,
                ContentField,
                "Logo must be a still image; animated images are not accepted."),
            _ => Result.Invalid<BrandingLogo>(InvalidUploadDetail, ContentField, UndecodableDetail)
        };
    }

    private static bool IsAllowedType(string? declaredContentType) =>
        (MediaTypeHeaderValue.TryParse(declaredContentType, out var mediaType) ? mediaType.MediaType : null)?.ToUpperInvariant()
            is "IMAGE/PNG" or "IMAGE/JPEG" or "IMAGE/WEBP";

    private Result<BrandingLogo> Reencode(ReadOnlyMemory<byte> sanitized, CancellationToken ct)
    {
        ImageProcessingResult processed;
        try
        {
            using var stream = MemoryMarshal.TryGetArray(sanitized, out var segment)
                ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
                : new MemoryStream(sanitized.ToArray(), writable: false);
            processed = MagickImageProcessor.Process(new ImageProcessingRequest(stream, Variants, uploadLimits), ct);
        }
        catch (ImageProcessingException)
        {
            return Result.Invalid<BrandingLogo>(InvalidUploadDetail, ContentField, UndecodableDetail);
        }

        foreach (var variant in processed.Variants)
        {
            if (variant.Content.Length <= BrandingLogoLimits.MaxEncodedBytes)
            {
                return Result.Ok(BrandingLogo.FromEncodedBytes(variant.Content));
            }
        }

        return Result.Invalid<BrandingLogo>(InvalidUploadDetail, ContentField, "Logo is too detailed to be reduced to the allowed size.");
    }

    private static ImageVariantRequest Variant(int edge, int quality) =>
        new($"logo-{edge}-{quality}", ImageOutputFormat.WebP, edge, quality, edge);

    [LoggerMessage(EventId = 4603, EventName = "LogoScannerFailed", Level = LogLevel.Warning, Message = "Logo upload scanner failed. Failure type: {FailureType}.")]
    private static partial void LogScannerFailure(ILogger logger, string failureType);
}
