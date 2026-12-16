using SharedKernel.InputNormalization;
using SharedKernel.MalwareScanning;

namespace SharedKernel.ImageIntake;

/// <summary>An image that passed the intake: its sanitized bytes and what the intake learned about them.</summary>
/// <param name="Bytes">The sanitized bytes, with metadata removed except for AVIF (see <paramref name="MetadataRemoved" />). They are not a view of the upload.</param>
/// <param name="MediaType">The canonical media type and extension of the recognized format.</param>
/// <param name="Width">The width in pixels, from the image header.</param>
/// <param name="Height">The height in pixels, from the image header.</param>
/// <param name="MetadataRemoved">Whether the sanitizer removed the metadata; <see langword="false" /> for AVIF.</param>
/// <param name="ScanVerdict">Whether the raw bytes <see cref="UploadScanVerdict.Passed" /> scanning or scanning was <see cref="UploadScanVerdict.Disabled" />.</param>
public sealed record AcceptedImage(
    ReadOnlyMemory<byte> Bytes,
    RasterImageMediaType MediaType,
    int Width,
    int Height,
    bool MetadataRemoved,
    UploadScanVerdict ScanVerdict);
