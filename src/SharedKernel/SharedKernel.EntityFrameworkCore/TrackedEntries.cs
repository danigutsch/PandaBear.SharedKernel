using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>The tracked entries of a context, with the principal of a foreign key found by its key values.</summary>
/// <param name="changeTracker">The change tracker.</param>
internal sealed class TrackedEntries(ChangeTracker changeTracker)
{
    private readonly Dictionary<IKey, Dictionary<object?[], EntityEntry>> principals = [];

    /// <summary>Gets the entries, after changes were detected.</summary>
    public IReadOnlyList<EntityEntry> Entries { get; } = [.. changeTracker.Entries()];

    /// <summary>Finds the principals that a dependent entry references, and referenced when it was read.</summary>
    /// <param name="dependent">The dependent entry.</param>
    /// <param name="foreignKey">The foreign key.</param>
    /// <returns>The entries: none for an optional reference without a value, and two when the reference changed.</returns>
    /// <exception cref="InvalidOperationException">A principal is not tracked.</exception>
    public IEnumerable<EntityEntry> FindPrincipals(EntityEntry dependent, IForeignKey foreignKey)
    {
        var references = foreignKey.Properties.Select(dependent.Property).ToArray();
        if (dependent.State is not EntityState.Added)
        {
            foreach (var principal in Find([.. references.Select(static reference => reference.OriginalValue)]))
            {
                yield return principal;
            }
        }

        // WHY: The row of a deleted entry is the one that was read, whatever its properties hold.
        if (dependent.State is not EntityState.Deleted)
        {
            foreach (var principal in Find([.. references.Select(static reference => reference.CurrentValue)]))
            {
                yield return principal;
            }
        }

        IEnumerable<EntityEntry> Find(object?[] values)
        {
            if (values.Contains(null))
            {
                return [];
            }

            return IndexOf(foreignKey.PrincipalKey).TryGetValue(values, out var principal)
                ? [principal]
                : throw new InvalidOperationException(
                    $"A change of {dependent.Metadata.DisplayName()} changes the version of its {foreignKey.PrincipalEntityType.DisplayName()}, which the context does not track. "
                    + $"Load it in the same context, or declare with {nameof(RecordVersionBuilderExtensions.RaisesRecordVersion)}(false) that the entity is not part of it.");
        }
    }

    private Dictionary<object?[], EntityEntry> IndexOf(IKey key)
    {
        if (!principals.TryGetValue(key, out var index))
        {
            index = new Dictionary<object?[], EntityEntry>(new KeyValuesComparer(key));
            foreach (var entry in Entries.Where(entry => key.DeclaringEntityType.IsAssignableFrom(entry.Metadata)))
            {
                index[[.. key.Properties.Select(property => entry.Property(property).CurrentValue)]] = entry;
            }

            principals.Add(key, index);
        }

        return index;
    }
}
