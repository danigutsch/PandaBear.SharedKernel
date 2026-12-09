namespace SharedKernel.Inventory.Tool;

/// <summary>The rules that make the client table worth having: every platform that an audience holds is answered by an app or by a stated gap, no platform is both, and every reference to a deployment or a published service exists.</summary>
internal static class ClientCatalogRules
{
    /// <summary>Checks the catalog against the deployments and, when declared, the portal catalog.</summary>
    /// <param name="catalog">The structurally valid catalog.</param>
    /// <param name="placement">Where services run.</param>
    /// <param name="portal">The portal catalog, or <see langword="null"/> when none is declared.</param>
    /// <param name="familyGroup">The tile group that counts as family-facing, or <see langword="null"/>.</param>
    /// <exception cref="FormatException">An entry breaks a rule; the message names the service and the platforms or reference, never a value.</exception>
    internal static void Check(ClientCatalog catalog, ClientPlacement placement, PortalCatalog? portal, string? familyGroup)
    {
        foreach (var entry in catalog.Entries)
        {
            var covered = entry.Covered;
            var answered = covered.Union(entry.Gaps.Keys).ToHashSet(StringComparer.Ordinal);
            var missing = ClientVocabulary.Required[entry.Reach].Where(platform => !answered.Contains(platform)).ToArray();
            var both = covered.Intersect(entry.Gaps.Keys).ToArray();
            if (missing.Length > 0 || both.Length > 0)
            {
                throw new FormatException($"{entry.Service}: no client and no gap reason for [{string.Join(", ", missing)}]; both a client and a gap for [{string.Join(", ", both)}].");
            }

            if (entry.App is { } app && (entry.Planned || !(placement.Apps.Contains(app) || placement.Standby.Contains(app))))
            {
                throw new FormatException($"{entry.Service}: the app is not deployed by either file, or the service is planned and nothing deploys it yet.");
            }
        }

        if (portal is not null)
        {
            CheckPortal(catalog, portal, familyGroup);
        }
    }

    private static void CheckPortal(ClientCatalog catalog, PortalCatalog portal, string? familyGroup)
    {
        var hosts = portal.Entries.ToDictionary(static entry => entry.Host, StringComparer.Ordinal);
        foreach (var entry in catalog.Entries)
        {
            var published = hosts.TryGetValue(entry.Service, out var site);
            if (published == entry.Planned)
            {
                throw new FormatException($"{entry.Service}: a live service must be a portal host and a planned one must not be.");
            }

            if (site is not null && entry.Reach != (IsFamily(site, familyGroup) ? "family" : "operator"))
            {
                throw new FormatException($"{entry.Service}: reach disagrees with the portal catalog.");
            }
        }

        var tagged = catalog.Entries.Select(static entry => entry.Service).ToHashSet(StringComparer.Ordinal);
        if (portal.Entries.Where(entry => IsFamily(entry, familyGroup) && !tagged.Contains(entry.Host)).Select(static entry => entry.Host).ToArray() is { Length: > 0 } untagged)
        {
            throw new FormatException($"Family-facing portal services with no client row: [{string.Join(", ", untagged)}].");
        }
    }

    private static bool IsFamily(PortalEntry entry, string? familyGroup) => entry.Audience == "family" || (familyGroup is not null && entry.Group == familyGroup);
}
