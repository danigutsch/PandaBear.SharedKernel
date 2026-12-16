using Microsoft.Extensions.Logging.Abstractions;
using SharedKernel.MalwareScanning;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>Creates a real logo intake around a scripted scanner.</summary>
internal static class LogoIntakes
{
    /// <summary>Creates the intake with default bounds.</summary>
    public static BrandingLogoIntake Create(IMalwareScanner scanner) =>
        new(scanner, new BrandingLogoIntakeOptions(), NullLogger<BrandingLogoIntake>.Instance);
}
