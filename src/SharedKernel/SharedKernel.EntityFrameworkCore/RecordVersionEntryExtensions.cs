using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Uses the version of a tracked record for what the change tracker cannot see.</summary>
public static class RecordVersionEntryExtensions
{
    /// <summary>
    /// Makes the next save fail with a concurrency conflict when the record or one of its parts changed after it was read. Use it for a record
    /// that a decision depends on and that the save does not change. It does not raise the version.
    /// </summary>
    /// <param name="record">The entry of the record.</param>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The entity has no record version, or is not tracked.</exception>
    public static void RequireUnchanged(this EntityEntry record) => FindTrackedVersion(record).IsModified = true;

    /// <summary>
    /// Counts the record as changed in the next save, for a change that no tracked part shows: a part that the context does not track, or a row
    /// that belongs to the record only in some cases. The version grows by one however many changes the save has. A new record keeps its version,
    /// and a deleted one needs none.
    /// </summary>
    /// <param name="record">The entry of the record.</param>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The entity has no record version, or is not tracked.</exception>
    public static void MarkRecordChanged(this EntityEntry record)
    {
        var version = FindTrackedVersion(record);
        if (record.State is EntityState.Unchanged or EntityState.Modified)
        {
            version.CurrentValue = (long)version.OriginalValue! + 1;
        }
    }

    private static PropertyEntry FindTrackedVersion(EntityEntry record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var version = RecordVersionModel.Of(record.Context.Model).FindVersion(record.Metadata)
            ?? throw new InvalidOperationException($"{record.Metadata.DisplayName()} has no record version.");
        return record.State is EntityState.Detached
            ? throw new InvalidOperationException($"The {record.Metadata.DisplayName()} is not tracked by the context, so its version is unknown.")
            : record.Property(version);
    }
}
