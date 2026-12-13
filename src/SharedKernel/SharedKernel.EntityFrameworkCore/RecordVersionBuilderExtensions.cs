using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Declares versioned records in the model: which property is the version, and which rows are part of the record.</summary>
/// <remarks>
/// A record consists of its own row and its parts. The parts are the owned types and the entities with a required foreign key to the record
/// or to another part. An entity with a record version of its own is a record, not a part of the one that it references.
/// </remarks>
public static class RecordVersionBuilderExtensions
{
    /// <summary>The annotation of a version property.</summary>
    internal const string PropertyAnnotation = "SharedKernel:RecordVersion";

    /// <summary>The annotation of a foreign key with the declared answer.</summary>
    internal const string RelationshipAnnotation = "SharedKernel:RaisesRecordVersion";

    /// <summary>
    /// Makes the property the version of the record that the entity is the root of. It is a concurrency token that grows by one in every save
    /// that changes the record or one of its parts. The context needs <see cref="RecordVersionOptionsExtensions.UseRecordVersions"/>.
    /// </summary>
    /// <param name="builder">The builder of the version property. The application maps it and never assigns it.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static PropertyBuilder<long> IsRecordVersion(this PropertyBuilder<long> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.IsConcurrencyToken().HasAnnotation(PropertyAnnotation, true);
    }

    /// <summary>
    /// Declares whether a change of the dependent entity is a change of the record that its principal belongs to. Use it where the default
    /// does not fit: <see langword="true"/> for an optional foreign key, and <see langword="false"/> for an entity that requires the record
    /// but is not part of it. Call it last, after the foreign key is configured.
    /// </summary>
    /// <typeparam name="TBuilder">The relationship builder type.</typeparam>
    /// <param name="builder">The relationship builder.</param>
    /// <param name="raises">Whether the dependent entity is part of the record.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static TBuilder RaisesRecordVersion<TBuilder>(this TBuilder builder, bool raises = true)
        where TBuilder : RelationshipBuilderBase
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Metadata.SetAnnotation(RelationshipAnnotation, raises);
        return builder;
    }

    /// <summary>
    /// Declares the same for a one-to-one relationship, whose builder does not share a base type with the other ones.
    /// </summary>
    /// <param name="builder">The relationship builder.</param>
    /// <param name="raises">Whether the dependent entity is part of the record.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ReferenceReferenceBuilder RaisesRecordVersion(this ReferenceReferenceBuilder builder, bool raises = true)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Metadata.SetAnnotation(RelationshipAnnotation, raises);
        return builder;
    }
}
