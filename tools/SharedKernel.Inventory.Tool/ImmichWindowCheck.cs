using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Decides which candidates are proven present. A candidate is proven only when the reports hold at least one media file for it, none of its files failed or is
/// missing, and every media file is still in the staging tree and comes back from the server's checksum check as present and not trashed. Anything else is a gap.
/// </summary>
internal static class ImmichWindowCheck
{
    /// <summary>Checks the candidates against the newest report rows and the server.</summary>
    /// <exception cref="HttpRequestException">The server refused a request.</exception>
    /// <exception cref="InvalidDataException">An answer is not in the documented shape.</exception>
    internal static async Task<ImmichWindowOutcome> Run(ImmichApi api, ImmichPhotosDeclaration photos, IReadOnlyList<string> candidates, Dictionary<string, JsonObject> rows, CancellationToken ct)
    {
        var all = candidates.ToDictionary(static id => id, static id => new ImmichWindowCandidate(id), StringComparer.Ordinal);
        Collect(photos.Window, all, rows);
        var checksums = new Dictionary<string, string>(StringComparer.Ordinal);
        var owner = new Dictionary<string, ImmichWindowCandidate>(StringComparer.Ordinal);
        foreach (var candidate in all.Values)
        {
            await Stage(candidate, photos.MaxFileBytes, checksums, owner, ct).ConfigureAwait(false);
        }

        var verdicts = checksums.Count == 0 ? new Dictionary<string, ImmichUploadVerdict>() : await ImmichUploadCheck.Ask(api, checksums, ct).ConfigureAwait(false);
        foreach (var (name, candidate) in owner)
        {
            if (!verdicts.TryGetValue(name, out var verdict) || verdict != ImmichUploadVerdict.Present)
            {
                candidate.Gaps.Add($"{ForgejoOutputText.Clean(name)}: {(verdict == ImmichUploadVerdict.Trashed ? "only in the server's trash" : "not on the server")}");
            }
        }

        return new([.. candidates.Where(id => all[id].Gaps.Count == 0)], all.ToDictionary(static pair => pair.Key, static pair => (IReadOnlyList<string>)pair.Value.Gaps, StringComparer.Ordinal));
    }

    private static void Collect(ImmichWindowFormat format, Dictionary<string, ImmichWindowCandidate> all, Dictionary<string, JsonObject> rows)
    {
        foreach (var (name, row) in rows)
        {
            if (row[format.IdentifierField] is not JsonValue value || !value.TryGetValue<string>(out var id) || !all.TryGetValue(id, out var candidate))
            {
                continue;
            }

            candidate.Reported = true;
            if (ImmichWindowReports.Failure(row, format.FailureFields) is { } failure)
            {
                candidate.Gaps.Add($"{ForgejoOutputText.Clean(name)}: {ForgejoOutputText.Clean(failure)}");
            }
            else if (!format.SidecarFlags.Any(flag => ImmichWindowReports.Marked(row, flag)))
            {
                candidate.Media.Add(name);
            }
        }
    }

    private static async Task Stage(ImmichWindowCandidate candidate, long limit, Dictionary<string, string> checksums, Dictionary<string, ImmichWindowCandidate> owner, CancellationToken ct)
    {
        if (!candidate.Reported)
        {
            candidate.Gaps.Add("in no report; never exported");
        }
        else if (candidate.Media.Count == 0 && candidate.Gaps.Count == 0)
        {
            candidate.Gaps.Add("no media file exported, only sidecars");
        }

        if (candidate.Gaps.Count > 0)
        {
            return;
        }

        foreach (var path in candidate.Media)
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                candidate.Gaps.Add($"{ForgejoOutputText.Clean(path)}: gone from staging, nothing to hash");
            }
            else if (info.Length > limit)
            {
                candidate.Gaps.Add($"{ForgejoOutputText.Clean(path)}: larger than the declared limit");
            }
            else
            {
                checksums[path] = await ImmichChecksum.OfFile(path, ct).ConfigureAwait(false);
                owner[path] = candidate;
            }
        }
    }
}
