namespace SharedKernel.Branding;

/// <summary>Defines the protocol bound of a stored Branding logo.</summary>
public static class BrandingLogoLimits
{
    /// <summary>
    /// Largest re-encoded logo in bytes. The source store, the event contract and the projection all enforce it, so a
    /// consumer cannot change it on its own; its base64 data URI stays under 60,000 characters.
    /// </summary>
    public const int MaxEncodedBytes = 40 * 1024;
}
