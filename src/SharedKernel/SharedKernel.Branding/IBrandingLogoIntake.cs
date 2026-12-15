using SharedKernel.Results;

namespace SharedKernel.Branding;

/// <summary>
/// Turns an uploaded image into a normalized <see cref="BrandingLogo" />. An implementation validates the declared type, bounds
/// the size, scans for malware and re-encodes the image so metadata is stripped and dimensions and bytes are bounded.
/// </summary>
public interface IBrandingLogoIntake
{
    /// <summary>Validates, scans and re-encodes an uploaded logo.</summary>
    /// <param name="content">The upload body.</param>
    /// <param name="declaredContentType">The declared <c>Content-Type</c> of the upload.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The content-addressed logo, a validation failure for an unacceptable image, or an unavailable failure when the scanner
    /// cannot decide.
    /// </returns>
    ValueTask<Result<BrandingLogo>> Process(Stream content, string? declaredContentType, CancellationToken ct);
}
