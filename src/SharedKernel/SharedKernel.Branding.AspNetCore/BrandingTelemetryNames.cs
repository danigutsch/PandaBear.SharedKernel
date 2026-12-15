namespace SharedKernel.Branding.AspNetCore;

/// <summary>Names the meter of the Branding endpoints, so a host can register it with its telemetry pipeline.</summary>
public static class BrandingTelemetryNames
{
    /// <summary>The name of the meter that carries the Branding cache and revision instruments.</summary>
    public const string Name = "SharedKernel.Branding.AspNetCore";
}
