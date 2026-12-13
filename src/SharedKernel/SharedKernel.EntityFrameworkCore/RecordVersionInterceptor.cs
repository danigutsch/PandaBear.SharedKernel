using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Raises the version of every record that a save changes, before the save computes its statements.</summary>
internal sealed class RecordVersionInterceptor : SaveChangesInterceptor
{
    private RecordVersionInterceptor()
    {
    }

    /// <summary>Gets the interceptor. It keeps no state, so every context shares it.</summary>
    public static RecordVersionInterceptor Instance { get; } = new();

    /// <summary>Fails when the model declares record versions that the context never raises.</summary>
    /// <param name="context">The context that is about to save.</param>
    /// <exception cref="InvalidOperationException">The context options lack <c>UseRecordVersions</c>.</exception>
    public static void EnsureRegistered(DbContext context)
    {
        if (!RecordVersionModel.Of(context.Model).IsEmpty
            && context.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.Interceptors?.Contains(Instance) is not true)
        {
            throw new InvalidOperationException(
                $"The model of {context.GetType().Name} declares record versions, but nothing raises them. Call UseRecordVersions() on the options of the context.");
        }
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Raise(eventData.Context);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Raise(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Raise(DbContext? context)
    {
        if (context is null || RecordVersionModel.Of(context.Model) is not { IsEmpty: false } records)
        {
            return;
        }

        var tracked = new TrackedEntries(context.ChangeTracker);
        var changed = new HashSet<EntityEntry>();
        var pending = new Stack<EntityEntry>(tracked.Entries.Where(entry => IsChanged(entry, records.FindVersion(entry.Metadata))));
        while (pending.TryPop(out var entry))
        {
            if (!changed.Add(entry))
            {
                continue;
            }

            foreach (var owner in records.GetOwners(entry.Metadata))
            {
                foreach (var principal in tracked.FindPrincipals(entry, owner))
                {
                    pending.Push(principal);
                }
            }
        }

        foreach (var entry in changed.Where(entry => records.FindVersion(entry.Metadata) is not null))
        {
            entry.MarkRecordChanged();
        }
    }

    /// <summary>A record of which only the version is modified is one that the save requires to be unchanged, or whose version it already raises.</summary>
    private static bool IsChanged(EntityEntry entry, IProperty? version) => entry.State switch
    {
        EntityState.Added or EntityState.Deleted => true,
        EntityState.Modified => version is null
            || entry.Properties.Any(property => property.IsModified && property.Metadata != version)
            || entry.ComplexProperties.Any(static property => property.IsModified)
            || entry.ComplexCollections.Any(static property => property.IsModified),
        _ => false,
    };
}
