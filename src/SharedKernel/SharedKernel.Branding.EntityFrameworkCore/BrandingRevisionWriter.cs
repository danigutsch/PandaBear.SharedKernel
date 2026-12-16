using Microsoft.EntityFrameworkCore;
using SharedKernel.BuildingBlocks;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.Branding.EntityFrameworkCore;

/// <summary>Commits a Branding settings row with its immutable history entry and state-transfer event in one save.</summary>
/// <param name="dbContext">The Branding database context.</param>
/// <param name="events">The publisher of the Branding integration events.</param>
/// <param name="timeProvider">The clock used for the commit timestamp.</param>
internal sealed class BrandingRevisionWriter(DbContext dbContext, BrandingEventPublisher events, TimeProvider timeProvider)
{
    private static readonly NpgsqlConstraintViolationParser ViolationParser = new();

    /// <summary>
    /// Two writers committing the same revision collide on the revision rule or on the concurrency token: both are a lost
    /// race. Every other persistence failure propagates unchanged.
    /// </summary>
    /// <exception cref="BrandingRevisionConflictException">Another writer committed the revision first.</exception>
    public async Task Commit(BrandingSettingsRecord current, CancellationToken ct)
    {
        var committedAt = timeProvider.GetUtcNow();
        dbContext.Set<BrandingSettingsRevisionRecord>().Add(BrandingSettingsRevisionRecord.Capture(current, committedAt));
        await events.Enqueue(current, Guid.CreateVersion7(), committedAt, ct).ConfigureAwait(false);

        try
        {
            await dbContext.SaveChangesTranslatingUniqueViolations(ViolationParser, ct).ConfigureAwait(false);
        }
        catch (UniqueConstraintViolationException exception) when (exception.Rule == BrandingSettingsRevisionRecord.UniqueRule)
        {
            throw new BrandingRevisionConflictException("Branding settings changed by another writer.", exception);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new BrandingRevisionConflictException("Branding settings changed by another writer.", exception);
        }
    }
}
