using System.Diagnostics;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.MalwareScanning;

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

        var lease = await Spool(content, options, ct).ConfigureAwait(false);
        if (lease is null)
        {
            return new ImageIntakeResult(ImageIntakeStatus.InvalidLength);
        }

        await using var ownedLease = lease.ConfigureAwait(false);
        var upload = lease.Content;
        if (upload.Length == 0)
        {
            return new ImageIntakeResult(ImageIntakeStatus.InvalidLength);
        }

        var started = Stopwatch.GetTimestamp();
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

        return await Admit(upload, declared, scan.Verdict, options, ct).ConfigureAwait(false);
    }

    /// <summary>Spools the upload within its size bound, or returns <see langword="null"/> when its length is invalid.</summary>
    private static async ValueTask<SeekableContent?> Spool(Stream content, ImageIntakeOptions options, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        SeekableContent? lease;
        try
        {
            lease = await SeekableContent.Create(content, options.MaxBytes, options.SpoolMemoryThresholdBytes, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            lease = null;
        }

        Report(options, ImageIntakeStage.Spool, started);
        return lease;
    }

    /// <summary>Sanitizes the scanned bytes, checks the format against the declared type, and reads the size within the decode limits.</summary>
    private static async ValueTask<ImageIntakeResult> Admit(
        Stream upload,
        RasterImageMediaType declared,
        UploadScanVerdict verdict,
        ImageIntakeOptions options,
        CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var sanitized = await ImageIntakeDecoding.Sanitize(upload, options, ct).ConfigureAwait(false);
        Report(options, ImageIntakeStage.Sanitize, started);
        if (sanitized.IsFailure)
        {
            return new ImageIntakeResult(ImageIntakeDecoding.StatusOf(sanitized.ErrorDetails?.ValidationErrors?.Values.SelectMany(static messages => messages).FirstOrDefault()));
        }

        var image = sanitized.Value;
        if (!string.Equals(image.ContentType, declared.MediaType, StringComparison.Ordinal))
        {
            return new ImageIntakeResult(ImageIntakeStatus.TypeMismatch);
        }

        started = Stopwatch.GetTimestamp();
        var probed = ImageIntakeDecoding.TryProbe(image, options);
        Report(options, ImageIntakeStage.Probe, started);
        if (probed is not { } size)
        {
            return new ImageIntakeResult(ImageIntakeStatus.Undecodable);
        }

        if (options.RejectAnimation && size.IsAnimated)
        {
            return new ImageIntakeResult(ImageIntakeStatus.Animated);
        }

        return new ImageIntakeResult(
            ImageIntakeStatus.Accepted,
            new AcceptedImage(image.Bytes, declared, size.Width, size.Height, image.MetadataRemoved, verdict));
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

    private static void Report(ImageIntakeOptions options, ImageIntakeStage stage, long started) =>
        options.Hooks?.StageCompleted?.Invoke(stage, Stopwatch.GetElapsedTime(started));
}
