using System.Text.Json;

namespace SharedKernel.Backups.Restic;

/// <summary>A snapshot from the output of <c>restic snapshots --json</c>.</summary>
/// <param name="Id">The full ID.</param>
/// <param name="Time">When the snapshot was made.</param>
/// <param name="IsProof">Whether the snapshot has the tag <c>proof</c>, which marks a snapshot of a trial and not of a backup.</param>
/// <param name="Paths">The paths that the snapshot holds. They are text from the server without control characters.</param>
internal sealed record Snapshot(string Id, DateTimeOffset Time, bool IsProof, IReadOnlyList<string> Paths)
{
    private const string ProofTag = "proof";

    /// <summary>
    /// Returns the latest snapshot. One that is a full backup comes before every proof.
    /// </summary>
    /// <param name="list">The output of restic.</param>
    /// <param name="root">The directory that the snapshot must hold, in the spelling of the snapshot tree, or <see langword="null"/> for any.</param>
    /// <param name="id">The full ID that the snapshot must have, or <see langword="null"/> for any.</param>
    /// <exception cref="InvalidOperationException">The output is not understood.</exception>
    public static Snapshot? Latest(string list, string? root, string? id)
    {
        try
        {
            using var document = JsonDocument.Parse(list);
            return document.RootElement.EnumerateArray()
                .Select(row => Read(row, root))
                .OfType<Snapshot>()
                .Where(snapshot => id is null || snapshot.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                .OrderBy(static snapshot => snapshot.IsProof)
                .ThenByDescending(static snapshot => snapshot.Time)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // WHY: The cause can quote the output, so it is not kept.
            throw new InvalidOperationException("The list of snapshots of restic is not understood.");
        }
    }

    /// <summary>Returns the snapshot of a row, or <see langword="null"/> when it does not hold the root.</summary>
    private static Snapshot? Read(JsonElement row, string? root)
    {
        string?[] paths = [.. row.GetProperty("paths").EnumerateArray().Select(static path => path.GetString())];
        var id = row.GetProperty("id").GetString();
        var time = row.GetProperty("time");
        if (paths.Length == 0 || paths.Any(static path => string.IsNullOrEmpty(path) || path.Any(char.IsControl)) || !BackupRules.IsSha256(id) || !HasZone(time.GetString()))
        {
            throw new FormatException();
        }

        if (root is not null && !paths.Any(path => SnapshotPath.Tree(path!) == root))
        {
            return null;
        }

        var isProof = row.TryGetProperty("tags", out var tags) && tags.ValueKind != JsonValueKind.Null
            && tags.EnumerateArray().Any(static tag => tag.GetString() == ProofTag);
        return new Snapshot(id!, time.GetDateTimeOffset(), isProof, paths!);
    }

    /// <summary>Reports whether a time names its zone; without one it would be read in the zone of the reader.</summary>
    private static bool HasZone(string? time) => time is { Length: > 6 } && (time[^1] == 'Z' || (time[^6] is '+' or '-' && time[^3] == ':'));
}
