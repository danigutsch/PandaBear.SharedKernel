using Microsoft.EntityFrameworkCore;

namespace SharedKernel.Idempotency.EntityFrameworkCore;

/// <summary>Deletes one idempotency entry through the context, treating a concurrent delete as success.</summary>
internal static class IdempotencyEntryRemoval
{
    /// <summary>Removes the entry of <paramref name="operation"/> and reports whether this call found it.</summary>
    public static async ValueTask<bool> Remove(DbContext dbContext, IdempotencyOperation operation, CancellationToken ct)
    {
        var entry = await dbContext.Set<IdempotencyEntryEntity>()
            .FindAsync([operation.Scope.Value, operation.Key.Value], ct).ConfigureAwait(false);
        if (entry is null)
        {
            return false;
        }

        dbContext.Set<IdempotencyEntryEntity>().Remove(entry);
        try
        {
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException exception) when (exception.Entries.Any(candidate => ReferenceEquals(candidate.Entity, entry)))
        {
            // WHY: A concurrent caller removed the row between the read and the delete; the entry is gone either way.
            dbContext.Entry(entry).State = EntityState.Detached;
            return false;
        }

        return true;
    }
}
