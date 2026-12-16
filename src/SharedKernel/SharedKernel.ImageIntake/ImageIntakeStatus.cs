namespace SharedKernel.ImageIntake;

/// <summary>How an image intake ended. The host maps each status to its own message, status code and metric.</summary>
public enum ImageIntakeStatus
{
    /// <summary>The image passed every step; <see cref="ImageIntakeResult.Image" /> holds it.</summary>
    Accepted,

    /// <summary>The upload is empty or longer than <see cref="ImageIntakeOptions.MaxBytes" />.</summary>
    InvalidLength,

    /// <summary>The declared content type is missing, malformed, not a raster image type, or not allowed (AVIF without <see cref="ImageIntakeOptions.AllowAvif" />).</summary>
    UnsupportedDeclaredType,

    /// <summary>The scanner detected malware. Map it to an invalid-upload answer.</summary>
    ScanRejected,

    /// <summary>The scanner failed, threw or answered nothing usable. Map it to a service-unavailable answer; a retry can succeed.</summary>
    ScannerUnavailable,

    /// <summary>The bytes are not an accepted image format, whatever the declared type says.</summary>
    NotAnImage,

    /// <summary>The image structure is damaged or uses a layout that is not accepted.</summary>
    Malformed,

    /// <summary>The image is animated and <see cref="ImageIntakeOptions.RejectAnimation" /> is set.</summary>
    Animated,

    /// <summary>The image header states a width or height above the accepted size.</summary>
    DimensionsTooLarge,

    /// <summary>The recognized format differs from the declared content type.</summary>
    TypeMismatch,

    /// <summary>The image could not be decoded, or decoding it would exceed <see cref="ImageIntakeOptions.DecodeLimits" />.</summary>
    Undecodable
}
