using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.Idempotency.EntityFrameworkCore;

/// <summary>
/// Finds the idempotency entries that <see cref="IdempotencyServiceCollectionExtensions.AddIdempotencyStore{TContext}(Microsoft.Extensions.DependencyInjection.IServiceCollection)"/>
/// maps in a model, so a provider package can map a table whose rows depend on an entry and address its columns.
/// </summary>
public static class IdempotencyEntryModel
{
    /// <summary>The property that holds the operation scope; with <see cref="KeyProperty"/> it forms the primary key.</summary>
    public const string ScopeProperty = nameof(IdempotencyEntryEntity.Scope);

    /// <summary>The property that holds the operation key; with <see cref="ScopeProperty"/> it forms the primary key.</summary>
    public const string KeyProperty = nameof(IdempotencyEntryEntity.Key);

    /// <summary>The property that holds the <see cref="IdempotencyEntryState"/> of the entry, stored as its name.</summary>
    public const string StateProperty = nameof(IdempotencyEntryEntity.State);

    /// <summary>Gets the entity type of the idempotency entries in a model that is being built, adding it when it is not mapped yet.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    /// <returns>The mutable entity type; its <see cref="IReadOnlyTypeBase.Name"/> names it in relationships.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelBuilder"/> is <see langword="null"/>.</exception>
    public static IMutableEntityType Entity(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        return modelBuilder.Entity<IdempotencyEntryEntity>().Metadata;
    }

    /// <summary>Finds the entity type of the idempotency entries in a built model.</summary>
    /// <param name="model">The model.</param>
    /// <returns>The entity type, or <see langword="null"/> when the model does not map idempotency entries.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
    public static IEntityType? Find(IModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        return model.FindEntityType(typeof(IdempotencyEntryEntity));
    }
}
