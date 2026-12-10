using System.Globalization;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Opens the newest archive in a restored directory and says what is really in it. Jellyfin keeps its state in SQLite and a hot file copy can come back internally consistent but stale,
/// so the backup is the archive that Jellyfin's own backup writes while it runs. An archive is refused when it is absent, empty, damaged, from a newer server than the deployed one,
/// written without the database, or holds fewer accounts than expected. The account table is read from the archive's JSON, never from a database.
/// </summary>
internal static class JellyfinRestoreChecker
{
    private const string ManifestName = "manifest.json";
    private const string UsersName = "Database/Users.json";

    /// <summary>Checks a restored directory.</summary>
    /// <param name="directory">The directory that the archive was restored into.</param>
    /// <param name="minimumUsers">The fewest accounts that the archive may carry.</param>
    /// <param name="deployed">The server version that the stack pins, or <see langword="null"/> to skip the comparison.</param>
    /// <param name="ct">Cancels the check.</param>
    internal static async Task<SmokeVerdict> Check(string directory, int minimumUsers, string? deployed, CancellationToken ct)
    {
        var root = new DirectoryInfo(directory);
        if (!root.Exists || root.LinkTarget is not null || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return SmokeVerdict.Fail("the restore directory is not a directory (or is a link) - the restore put nothing here");
        }

        var newest = Newest(root);
        if (newest is null)
        {
            return SmokeVerdict.Fail("no .zip in the restore directory: restic exits 0 having restored nothing when --include misses the path, so an empty tree is the shape a silently failed restore takes");
        }

        if (newest.Length == 0)
        {
            return SmokeVerdict.Fail($"{PlacementText.Clean(newest.Name)} is empty");
        }

        using var archive = JellyfinArchive.Open(newest.FullName, out var opening);
        return archive is null
            ? SmokeVerdict.Fail($"{PlacementText.Clean(newest.Name)} {opening}")
            : await Inspect(archive, PlacementText.Clean(newest.Name), minimumUsers, deployed, ct).ConfigureAwait(false);
    }

    private static FileInfo? Newest(DirectoryInfo root)
        => root.EnumerateFiles("*.zip", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseSensitive, IgnoreInaccessible = true })
            .OrderBy(static file => file.LastWriteTimeUtc).ThenBy(static file => file.FullName, StringComparer.Ordinal).LastOrDefault();

    private static async Task<SmokeVerdict> Inspect(JellyfinArchive archive, string name, int minimumUsers, string? deployed, CancellationToken ct)
    {
        if (await archive.Damage(ct).ConfigureAwait(false) is { } damage)
        {
            return SmokeVerdict.Fail($"{name}: {damage}");
        }

        using var manifest = await Document(archive, ManifestName, JsonValueKind.Object, ct).ConfigureAwait(false);
        if (manifest is null)
        {
            return SmokeVerdict.Fail($"{name}: {ManifestName} is absent, too large, or did not parse to an object");
        }

        var refusal = Refusal(manifest.RootElement, name, deployed, out var writtenBy);
        if (refusal is not null)
        {
            return SmokeVerdict.Fail(refusal);
        }

        using var users = await Document(archive, UsersName, JsonValueKind.Array, ct).ConfigureAwait(false);
        if (users is null)
        {
            return SmokeVerdict.Fail($"{name}: {UsersName} is absent, too large, or did not parse to an array");
        }

        var accounts = users.RootElement.GetArrayLength();
        return accounts < minimumUsers
            ? SmokeVerdict.Fail($"{accounts.ToString(CultureInfo.InvariantCulture)} account(s) in {UsersName}, expected at least {minimumUsers.ToString(CultureInfo.InvariantCulture)}: a table that parses and holds nobody is what a backup of a FRESHLY REINSTALLED server also looks like")
            : SmokeVerdict.Pass($"{accounts.ToString(CultureInfo.InvariantCulture)} account(s) in {name}, written by Jellyfin {PlacementText.Clean(writtenBy!)} on {JellyfinManifest.Created(manifest.RootElement)}");
    }

    private static string? Refusal(JsonElement manifest, string name, string? deployed, out string? writtenBy)
    {
        writtenBy = JellyfinManifest.ServerVersion(manifest);
        if (writtenBy is null)
        {
            return $"{name}: {ManifestName} names no server version, so nothing here can say whether the archive is restorable into the pinned image";
        }

        if (deployed is not null)
        {
            var written = JellyfinVersion.Parse(writtenBy);
            var pinned = JellyfinVersion.Parse(deployed);
            if (written is null || pinned is null)
            {
                return $"{PlacementText.Clean(written is null ? writtenBy : deployed)} is not a version this drill can compare";
            }

            if (JellyfinVersion.Newer(written, pinned))
            {
                return $"{name} was written by Jellyfin {PlacementText.Clean(writtenBy)} and the stack pins {PlacementText.Clean(deployed)}: a restore refuses an archive from a NEWER server than the one restoring it, so this cannot be restored into what is deployed";
            }
        }

        return JellyfinManifest.HasDatabase(manifest)
            ? null
            : $"{name} was written without the database - metadata and trickplay regenerate from the media, so an archive without it restores nobody's account and nobody's watch history";
    }

    private static async Task<JsonDocument?> Document(JellyfinArchive archive, string member, JsonValueKind kind, CancellationToken ct)
    {
        if (archive.Find(member) is not { } entry || await JellyfinArchive.Read(entry, ct).ConfigureAwait(false) is not { } bytes)
        {
            return null;
        }

        try
        {
            var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            if (document.RootElement.ValueKind == kind)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
