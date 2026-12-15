using System.Security.Cryptography;
using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Branding.Projection;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Builds Branding events and logos for the projection and contract tests.</summary>
internal static class BrandingEventFactory
{
    /// <summary>Epoch fixture value.</summary>
    public static readonly Guid Epoch = Guid.Parse("11111111-1111-7111-8111-111111111111");

    /// <summary>Event for the tests.</summary>
    public static BrandingSettingsChangedIntegrationEvent Event(
        long revision,
        Guid? epoch = null,
        string brandName = "Example Brand",
        Guid? eventId = null,
        BrandingLogo? logo = null) => new(
            eventId ?? Guid.CreateVersion7(),
            DateTimeOffset.UnixEpoch,
            epoch ?? Epoch,
            revision,
            brandName,
            "#112233",
            "#AABBCC",
            "#FFFFFF",
            "#000000",
            "Georgia",
            "system-ui",
            logo is null ? null : new Uri(BrandingLogoPath.For(logo.Sha256), UriKind.Relative),
            logo?.Sha256,
            logo?.ContentType,
            logo?.Content);

    /// <summary>Logo for the tests.</summary>
    public static BrandingLogo Logo(byte seed = 1) => BrandingLogo.FromEncodedBytes(new byte[] { seed, 2, 3, 4 });

    /// <summary>Sha256 for the tests.</summary>
    public static string Sha256(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Builds a reseed request with fixed reason, ticket and operator.</summary>
    /// <param name="expectedEpoch">The epoch the operator saw.</param>
    /// <param name="expectedRevision">The revision the operator saw.</param>
    /// <param name="targetEpoch">The epoch to adopt.</param>
    /// <param name="targetRevision">The revision to adopt.</param>
    /// <returns>The request.</returns>
    internal static BrandingReseedRequest Request(Guid? expectedEpoch, long? expectedRevision, Guid targetEpoch, long targetRevision) =>
        new(expectedEpoch, expectedRevision, Guid.CreateVersion7(), targetEpoch, targetRevision, "reason", "INC", "operator");
}
