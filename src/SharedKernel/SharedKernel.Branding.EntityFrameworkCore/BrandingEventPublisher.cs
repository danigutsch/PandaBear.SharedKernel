using Microsoft.EntityFrameworkCore;
using SharedKernel.Branding.IntegrationEvents;
using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Enqueues the state-transfer event of a Branding settings revision in the outbox of the same context.</summary>
/// <param name="dbContext">The Branding database context, which holds the logo that the event carries.</param>
/// <param name="outbox">The outbox that receives Branding integration events.</param>
internal sealed class BrandingEventPublisher(DbContext dbContext, IIntegrationEventOutbox outbox)
{
    /// <summary>Enqueues the full state of <paramref name="current"/>, with its logo, as one integration event.</summary>
    /// <exception cref="InvalidOperationException">The logo that the settings name is not stored.</exception>
    public async ValueTask Enqueue(BrandingSettingsRecord current, Guid eventId, DateTimeOffset occurredAt, CancellationToken ct)
    {
        var logo = await LoadLogo(current, ct).ConfigureAwait(false);
        await outbox.Enqueue(
            new BrandingSettingsChangedIntegrationEvent(
                eventId,
                occurredAt,
                current.SourceEpoch,
                current.SourceRevision,
                current.BrandName,
                current.PrimaryColor,
                current.AccentColor,
                current.BackgroundColor,
                current.TextColor,
                current.HeadingFontFamily,
                current.BodyFontFamily,
                current.LogoUri is null ? null : new Uri(current.LogoUri, UriKind.RelativeOrAbsolute),
                logo?.Sha256,
                logo?.ContentType,
                logo?.Content.AsMemory()),
            ct).ConfigureAwait(false);
    }

    private async Task<BrandingLogoRecord?> LoadLogo(BrandingSettingsRecord current, CancellationToken ct)
    {
        if (current.LogoSha256 is null)
        {
            return null;
        }

        return await dbContext.Set<BrandingLogoRecord>().FindAsync([current.LogoSha256], ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The stored Branding logo is missing.");
    }
}
