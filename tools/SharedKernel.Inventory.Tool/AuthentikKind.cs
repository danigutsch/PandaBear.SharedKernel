namespace SharedKernel.Inventory.Tool;

/// <summary>
/// One auditable class of Authentik object. <paramref name="Fields"/> is ordered because the declaration and the listing can spell the same object
/// differently, such as the embedded outpost, which is listed by <c>name</c> and also carries a <c>managed</c> value. A live object counts as declared
/// when any of its values at these fields is declared, and the first field present is the identity that a report prints.
/// </summary>
/// <param name="Key">The key of the kind in the declaration.</param>
/// <param name="Name">The name of the kind in reports and exports.</param>
/// <param name="Path">The list endpoint, relative to the API root. The polymorphic <c>all</c> listings include subclasses that nobody planned for.</param>
/// <param name="Fields">The identifying string members of a listed object.</param>
internal sealed record AuthentikKind(string Key, string Name, string Path, IReadOnlyList<string> Fields)
{
    /// <summary>Gets every kind that the audit lists.</summary>
    internal static IReadOnlyList<AuthentikKind> All { get; } =
    [
        new("flow", "flow", "flows/instances/", ["slug"]),
        new("application", "application", "core/applications/", ["slug"]),
        new("group", "group", "core/groups/?include_users=false", ["name"]),
        new("provider", "provider", "providers/all/", ["name"]),
        new("policy", "policy", "policies/all/", ["name"]),
        new("stage", "stage", "stages/all/", ["name"]),
        new("propertyMapping", "property mapping", "propertymappings/all/", ["name", "managed"]),
        new("outpost", "outpost", "outposts/instances/", ["name", "managed"]),
        new("brand", "brand", "core/brands/", ["domain"]),
        new("notificationRule", "notification rule", "events/rules/", ["name"]),
        new("notificationTransport", "notification transport", "events/transports/", ["name"]),
    ];
}
