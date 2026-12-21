namespace SharedKernel.Inventory.Tool;

/// <summary>Asserts that a restored Radicale collections tree is a usable calendar.</summary>
internal static class RadicaleRestoreChecker
{
    /// <summary>Walks the tree and lists every reason that it is not a calendar.</summary>
    /// <param name="root">The restored collection root.</param>
    /// <param name="canaryUid">The UID of the event that the configuration lane plants in the shared collection.</param>
    /// <param name="expect">The collections that must be present.</param>
    /// <param name="linkNames">The file names of the links that the site declares; such a link is accepted when it is relative and stays inside the root, and is never followed.</param>
    /// <param name="ct">Cancels the walk.</param>
    /// <returns>What was found, with no failure when the restore is proven.</returns>
    public static async Task<RadicaleRestoreResult> Check(string root, string canaryUid, IReadOnlyList<string> expect, IReadOnlyList<string> linkNames, CancellationToken ct)
    {
        var result = new RadicaleRestoreResult();
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(full))
        {
            // WHY: `restic restore --include <path>` exits 0 having written nothing when the path or tag does not match the snapshot, so "the command succeeded"
            // is not evidence that anything came back.
            result.Failures.Add("the restore directory does not exist - the restore produced nothing (a --include or --tag that matches no snapshot path exits 0)");
            return result;
        }

        if (new DirectoryInfo(full).LinkTarget is not null)
        {
            result.Failures.Add("the restore directory is a symbolic link, which is not followed");
            return result;
        }

        await RadicaleRestoreWalker.Walk(full, result, new(linkNames.ToHashSet(StringComparer.Ordinal), full), ct).ConfigureAwait(false);
        if (result.Collections.Count == 0)
        {
            result.Failures.Add($"not one directory holds a {RadicaleProps.FileName} - this is an empty restore, not a calendar");
        }

        foreach (var wanted in expect.Where(wanted => !result.Collections.Contains(wanted, StringComparer.Ordinal)))
        {
            result.Failures.Add($"{wanted}: missing from the restored tree (restored: {(result.Collections.Count == 0 ? "nothing" : PlacementText.List(result.Collections))})");
        }

        if (!result.Uids.Contains(canaryUid))
        {
            // WHY: Before any client has synced, an empty household calendar restores perfectly, so without the canary the drill would pass on a repository
            // that carries no item data at all.
            result.Failures.Add($"{canaryUid}: the canary event is not in the restored tree. Either the snapshot predates the configuration lane planting it, or item data did not survive the round trip");
        }

        return result;
    }
}
