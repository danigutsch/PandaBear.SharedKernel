using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>EF Core source recovery of Branding settings: republishing the current revision and rotating the source epoch.</summary>
/// <typeparam name="TContext">The context that holds the Branding model.</typeparam>
/// <param name="dbContext">The Branding database context.</param>
/// <param name="events">The publisher of the Branding integration events.</param>
/// <param name="timeProvider">The clock used for audit timestamps.</param>
internal sealed class EfBrandingSourceRecovery<TContext>(TContext dbContext, BrandingEventPublisher events, TimeProvider timeProvider) : IBrandingSourceRecovery
    where TContext : DbContext
{
    /// <inheritdoc />
    public async Task<BrandingReseedPublication> RepublishCurrent(
        string reason,
        string incidentReference,
        string actor,
        CancellationToken ct)
    {
        var current = await LoadRevisioned(ct).ConfigureAwait(false);
        var publication = new BrandingReseedPublication(Guid.CreateVersion7(), current.SourceEpoch, current.SourceRevision);
        var recordedAt = timeProvider.GetUtcNow();
        await events.Enqueue(current, publication.EventId, recordedAt, ct).ConfigureAwait(false);
        dbContext.Add(BrandingRecoveryAuditRecord.Create(
            "same-epoch-reseed", current.SourceEpoch, current.SourceRevision, publication, new BrandingRecoveryJustification(reason, incidentReference, actor), recordedAt));
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        return publication;
    }

    /// <inheritdoc />
    public async Task<BrandingReseedPublication> RotateEpoch(
        string reason,
        string incidentReference,
        string actor,
        CancellationToken ct)
    {
        var current = await LoadRevisioned(ct).ConfigureAwait(false);
        var (oldEpoch, oldRevision) = (current.SourceEpoch, current.SourceRevision);
        current.RotateEpoch(Guid.CreateVersion7());
        var publication = new BrandingReseedPublication(Guid.CreateVersion7(), current.SourceEpoch, current.SourceRevision);
        var recordedAt = timeProvider.GetUtcNow();
        dbContext.Set<BrandingSettingsRevisionRecord>().Add(BrandingSettingsRevisionRecord.Capture(current, recordedAt));
        await events.Enqueue(current, publication.EventId, recordedAt, ct).ConfigureAwait(false);
        dbContext.Add(BrandingRecoveryAuditRecord.Create(
            "epoch-rotation", oldEpoch, oldRevision, publication, new BrandingRecoveryJustification(reason, incidentReference, actor), recordedAt));
        await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        return publication;
    }

    private async Task<BrandingSettingsRecord> LoadRevisioned(CancellationToken ct) =>
        await dbContext.Set<BrandingSettingsRecord>().SingleOrDefaultAsync(settings => settings.Id == BrandingSettingsRecord.SettingsId, ct).ConfigureAwait(false) is { } current
            ? current
            : throw new InvalidOperationException("Branding revisions have not started; there is no snapshot to recover from.");
}
