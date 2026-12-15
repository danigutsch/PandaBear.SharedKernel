using System.Diagnostics;
using System.Runtime.InteropServices;
using SharedKernel.ImageProcessing;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.MalwareScanning;
using SharedKernel.UploadSanitizing.Images;

namespace SharedKernel.ImageIntake;

/// <summary>
/// Takes an uploaded raster image through the one safe order: bound the size, check the declared type, scan the raw bytes, sanitize,
/// check the format against the declared type, and read the size within the decode limits.
/// </summary>
/// <remarks>
/// The scan comes before any code parses the bytes. The sanitizer and the decoder read an attacker-chosen structure, so running
/// either on bytes that no scanner has seen exposes that parser to content the scanner would have refused. The declared type is
/// checked first because it only compares a header value and parses nothing. Messages, status codes and metrics stay with the host:
/// the intake returns an <see cref="ImageIntakeStatus" /> and reports durations and a scanner failure through
/// <see cref="ImageIntakeHooks" />.
/// </remarks>
public static class ImageUploadIntake
{
    /// <summary>Runs the intake.</summary>
    /// <param name="content">The upload, read from its current position and left open.</param>
    /// <param name="declaredContentType">The declared <c>Content-Type</c>. Parameters such as <c>charset</c> are ignored; a missing, empty, malformed or comma-separated value, or a type that is not an allowed raster image type, is <see cref="ImageIntakeStatus.UnsupportedDeclaredType" />. The declared type is only a claim; the recognized format must still match it.</param>
    /// <param name="scanner">The malware scanner.</param>
    /// <param name="options">The limits and policy.</param>
    /// <param name="ct">The cancellation token. Cancellation propagates; it is never a status.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content" />, <paramref name="scanner" /> or <paramref name="options" /> is <see langword="null" />.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> was cancelled.</exception>
    /// <exception cref="IOException">Spooling the upload failed.</exception>
    public static async ValueTask<ImageIntakeResult> Process(
        Stream content,
        string? declaredContentType,
        IMalwareScanner scanner,
        ImageIntakeOptions options,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(options);

        var declared = DeclaredType(declaredContentType, options);
        if (declared is null)
        {
            return new ImageIntakeResult(ImageIntakeStatus.UnsupportedDeclaredType);
        }

        var started = Stopwatch.GetTimestamp();
        SeekableContent lease;
        try
        {
            lease = await SeekableContent.Create(content, options.MaxBytes, options.SpoolMemoryThresholdBytes, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            Report(options, ImageIntakeStage.Spool, started);
            return new ImageIntakeResult(ImageIntakeStatus.InvalidLength);
        }

        Report(options, ImageIntakeStage.Spool, started);
        await using var ownedLease = lease.ConfigureAwait(false);
        var upload = lease.Content;
        if (upload.Length == 0)
        {
            return new ImageIntakeResult(ImageIntakeStatus.InvalidLength);
        }

        started = Stopwatch.GetTimestamp();
        var scan = await scanner.ScanUpload(upload, upload.Length, ct).ConfigureAwait(false);
        Report(options, ImageIntakeStage.Scan, started);
        if (scan.Failure is { } failure)
        {
            options.Hooks?.ScannerFailed?.Invoke(failure);
        }

        if (!scan.IsAccepted)
        {
            return new ImageIntakeResult(scan.Verdict is UploadScanVerdict.Rejected ? ImageIntakeStatus.ScanRejected : ImageIntakeStatus.ScannerUnavailable);
        }

        started = Stopwatch.GetTimestamp();
        var sanitized = await ImageSanitizer.Sanitize(upload, SanitizerOptions(options), ct).ConfigureAwait(false);
        Report(options, ImageIntakeStage.Sanitize, started);
        if (sanitized.IsFailure)
        {
            return new ImageIntakeResult(StatusOf(sanitized.ErrorDetails?.ValidationErrors?.Values.SelectMany(static messages => messages).FirstOrDefault()));
        }

        var image = sanitized.Value;
        if (!string.Equals(image.ContentType, declared.MediaType, StringComparison.Ordinal))
        {
            return new ImageIntakeResult(ImageIntakeStatus.TypeMismatch);
        }

        started = Stopwatch.GetTimestamp();
        ImageProbeResult probed;
        try
        {
            probed = Probe(image, options);
        }
        catch (ImageProcessingException)
        {
            Report(options, ImageIntakeStage.Probe, started);
            return new ImageIntakeResult(ImageIntakeStatus.Undecodable);
        }

        Report(options, ImageIntakeStage.Probe, started);
        if (options.RejectAnimation && probed.IsAnimated)
        {
            return new ImageIntakeResult(ImageIntakeStatus.Animated);
        }

        return new ImageIntakeResult(
            ImageIntakeStatus.Accepted,
            new AcceptedImage(image.Bytes, declared, probed.Width, probed.Height, image.MetadataRemoved, scan.Verdict));
    }

    private static RasterImageMediaType? DeclaredType(string? declaredContentType, ImageIntakeOptions options)
    {
        if (string.IsNullOrWhiteSpace(declaredContentType))
        {
            return null;
        }

        var semicolon = declaredContentType.IndexOf(';', StringComparison.Ordinal);
        var mediaType = semicolon < 0 ? declaredContentType : declaredContentType[..semicolon];
        if (mediaType.Contains(',', StringComparison.Ordinal))
        {
            return null;
        }

        var found = RasterImageMediaType.Find(mediaType);
        return found is null || (!options.AllowAvif && string.Equals(found.MediaType, "image/avif", StringComparison.Ordinal)) ? null : found;
    }

    private static ImageSanitizerOptions SanitizerOptions(ImageIntakeOptions options) => new()
    {
        MaxBytes = options.MaxBytes,
        MaxDimension = Math.Max(options.DecodeLimits.MaxWidth, options.DecodeLimits.MaxHeight),
        AllowAvif = options.AllowAvif,
        RejectAnimation = options.RejectAnimation,
    };

    private static ImageIntakeStatus StatusOf(string? message) => message switch
    {
        ImageSanitizer.TooLargeMessage => ImageIntakeStatus.InvalidLength,
        ImageSanitizer.NotAnImageMessage => ImageIntakeStatus.NotAnImage,
        ImageSanitizer.AnimatedMessage => ImageIntakeStatus.Animated,
        ImageSanitizer.DimensionsTooLargeMessage => ImageIntakeStatus.DimensionsTooLarge,
        _ => ImageIntakeStatus.Malformed
    };

    private static ImageProbeResult Probe(SanitizedImage image, ImageIntakeOptions options)
    {
        // The probe needs a seekable stream; the sanitized bytes live in one array, so the stream reads them in place.
        using var stream = MemoryMarshal.TryGetArray(image.Bytes, out var segment)
            ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(image.Bytes.ToArray(), writable: false);
        return MagickImageProcessor.Probe(stream, options.DecodeLimits);
    }

    private static void Report(ImageIntakeOptions options, ImageIntakeStage stage, long started) =>
        options.Hooks?.StageCompleted?.Invoke(stage, Stopwatch.GetElapsedTime(started));
}
