using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>The versioned records of a model: the version property of each root, and the relationships that make an entity a part.</summary>
internal sealed class RecordVersionModel
{
    private const string CacheAnnotation = "SharedKernel:RecordVersionModel";

    private readonly Dictionary<IEntityType, IProperty> versions = [];
    private readonly ILookup<IEntityType, IForeignKey> parts;

    private RecordVersionModel(IModel model)
    {
        foreach (var entityType in model.GetEntityTypes())
        {
            if (entityType.GetProperties().FirstOrDefault(static property => property.FindAnnotation(RecordVersionBuilderExtensions.PropertyAnnotation) is not null) is { } version)
            {
                versions.Add(entityType, version);
            }
        }

        parts = FindParts(model);
    }

    /// <summary>Gets a value indicating whether the model declares no versioned record.</summary>
    public bool IsEmpty => versions.Count == 0;

    /// <summary>Gets the versioned records of a model, which are read once per model.</summary>
    /// <param name="model">The model of a context.</param>
    /// <returns>The versioned records.</returns>
    public static RecordVersionModel Of(IModel model) =>
        model.GetOrAddRuntimeAnnotationValue(CacheAnnotation, static source => new RecordVersionModel(source!), model);

    /// <summary>Finds the version property of a record.</summary>
    /// <param name="entityType">The entity type.</param>
    /// <returns>The property, or <see langword="null"/> when the entity is not the root of a record.</returns>
    public IProperty? FindVersion(IEntityType entityType) => versions.GetValueOrDefault(entityType);

    /// <summary>Gets the relationships whose principal is the record, or a part of the record, that the entity is a part of.</summary>
    /// <param name="entityType">The entity type.</param>
    /// <returns>The foreign keys; empty for an entity that is no part.</returns>
    public IEnumerable<IForeignKey> GetOwners(IEntityType entityType) => parts[entityType];

    /// <summary>Returns whether the entity is the root of a record or a part of one.</summary>
    /// <param name="entityType">The entity type.</param>
    /// <returns><see langword="true"/> when a change of the entity changes a record.</returns>
    public bool IsVersioned(IEntityType entityType) => versions.ContainsKey(entityType) || parts.Contains(entityType);

    private ILookup<IEntityType, IForeignKey> FindParts(IModel model)
    {
        var candidates = model.GetEntityTypes()
            .SelectMany(entityType => entityType.GetForeignKeys().Where(key => IsOwner(entityType, key)).Select(key => (Part: entityType, Key: key)))
            .ToList();

        // WHY: A part can be reached through another part, so every pass over the candidates can make more of them parts.
        var versioned = new HashSet<IEntityType>(versions.Keys);
        int known;
        do
        {
            known = versioned.Count;
            versioned.UnionWith(candidates.Where(candidate => versioned.Contains(candidate.Key.PrincipalEntityType)).Select(static candidate => candidate.Part).ToList());
        }
        while (versioned.Count > known);

        return candidates.Where(candidate => versioned.Contains(candidate.Key.PrincipalEntityType)).ToLookup(static candidate => candidate.Part, static candidate => candidate.Key);
    }

    private bool IsOwner(IEntityType dependent, IForeignKey key) =>
        key.FindAnnotation(RecordVersionBuilderExtensions.RelationshipAnnotation)?.Value is bool declared
            ? declared
            : key.IsOwnership || (key.IsRequired && !versions.ContainsKey(dependent));
}
