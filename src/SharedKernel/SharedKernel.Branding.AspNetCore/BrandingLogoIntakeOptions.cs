namespace SharedKernel.Branding.AspNetCore;

/// <summary>Defines the size and dimension bounds of an uploaded Branding logo.</summary>
public sealed class BrandingLogoIntakeOptions
{
    /// <summary>Gets or sets the largest accepted upload in bytes.</summary>
    public int MaxUploadBytes { get; set; } = 1024 * 1024;

    /// <summary>Gets or sets the largest accepted decoded width or height of an upload, in pixels.</summary>
    public int MaxUploadEdgePixels { get; set; } = 2048;

    /// <summary>Gets or sets the largest accepted decoded pixel count of an upload.</summary>
    public long MaxUploadPixelCount { get; set; } = 4_000_000;

    /// <summary>Gets or sets the largest in-memory buffer for a non-seekable upload before it spools to a temporary file.</summary>
    public int SpoolMemoryThresholdBytes { get; set; } = 256 * 1024;
}
