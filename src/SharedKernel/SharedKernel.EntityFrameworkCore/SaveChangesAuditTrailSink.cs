using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using SharedKernel.AuditTrail;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// Stages audit entries on the <typeparamref name="TDbContext"/> whose SaveChanges is running (<see cref="CurrentSaveChangesDbContext"/>),
/// so each entry is written in the same save, and the same transaction, as the change it records.
/// </summary>
/// <remarks>
/// A domain-event handler that runs inside the save, such as one dispatched by <c>AddDomainEventDispatch</c> in
/// <c>PandaBear.SharedKernel.Domain.EntityFrameworkCore</c>, appends through this sink. An append outside such a save throws, so an audit
/// entry is never written on its own. Register it per entry type with
/// <see cref="SaveChangesAuditTrailSinkServiceCollectionExtensions.AddSaveChangesAuditTrailSink{TDbContext, TEntry}"/>; derive from it and
/// override <see cref="OnAppended"/> when an entry needs more bookkeeping in the same save.
/// </remarks>
/// <typeparam name="TDbContext">The context that stores the entries; it maps <typeparamref name="TEntry"/>.</typeparam>
/// <typeparam name="TEntry">The audit entry type.</typeparam>
public class SaveChangesAuditTrailSink<
    TDbContext,
    [DynamicallyAccessedMembers(
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors
        | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields
        | DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties
        | DynamicallyAccessedMemberTypes.Interfaces)] TEntry> : IAuditTrailSink<TEntry>
    where TDbContext : DbContext
    where TEntry : class, IAuditTrailEntry
{
    /// <summary>Adds the entry to the context whose save is running, then calls <see cref="OnAppended"/>.</summary>
    /// <param name="entry">The audit entry.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the entry has joined the save.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> is cancelled; nothing is added.</exception>
    /// <exception cref="InvalidOperationException">No <typeparamref name="TDbContext"/> is saving changes on this flow.</exception>
    public async ValueTask Append(TEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ct.ThrowIfCancellationRequested();

        if (CurrentSaveChangesDbContext.Current is not TDbContext dbContext)
        {
            throw new InvalidOperationException(
                $"{typeof(TEntry).Name} audit entries can only be appended while an {typeof(TDbContext).Name} is saving changes.");
        }

        dbContext.Set<TEntry>().Add(entry);
        await OnAppended(dbContext, entry, ct).ConfigureAwait(false);
    }

    /// <summary>Runs after the entry has been added to the saving context; the default does nothing.</summary>
    /// <param name="dbContext">The context whose save is running.</param>
    /// <param name="entry">The entry that was added.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the extra bookkeeping is done.</returns>
    protected virtual ValueTask OnAppended(TDbContext dbContext, TEntry entry, CancellationToken ct) => ValueTask.CompletedTask;
}
