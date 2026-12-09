namespace SharedKernel.Inventory.Tool;

/// <summary>Proves that one restored item is a whole iCalendar or vCard object with an identity to sync under. A pack restored from a corrupted repository yields plausibly sized files that stop in the middle of an object.</summary>
internal static class RadicaleItemCheck
{
    /// <summary>The largest item that is read, in bytes.</summary>
    internal const int Limit = 8 * 1024 * 1024;

    /// <summary>Checks one file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="rel">The name that a diagnostic gives it.</param>
    /// <param name="failures">Receives every reason that the file is not a whole object.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The UID, or <see langword="null"/> when the file is not a whole object with one.</returns>
    internal static async Task<string?> Check(string path, string rel, List<string> failures, CancellationToken ct)
    {
        var text = await RadicaleText.Read(path, rel, Limit, failures, ct).ConfigureAwait(false);
        if (text is null)
        {
            return null;
        }

        var lines = RadicaleIcal.Unfold(text).Where(static line => line.Trim().Length > 0).ToList();
        if (lines.Count == 0)
        {
            failures.Add($"{rel}: empty");
            return null;
        }

        var first = lines[0].Trim();
        var end = first switch { "BEGIN:VCALENDAR" => "END:VCALENDAR", "BEGIN:VCARD" => "END:VCARD", _ => null };
        if (end is null)
        {
            failures.Add($"{rel}: starts '{PlacementText.Clean(first[..Math.Min(first.Length, 30)])}', not a calendar or card");
            return null;
        }

        if (lines[^1].Trim() != end)
        {
            failures.Add($"{rel}: does not end with {end} - truncated object");
            return null;
        }

        var uid = RadicaleIcal.Uid(lines);
        if (string.IsNullOrEmpty(uid))
        {
            failures.Add($"{rel}: no UID - the item has no identity to sync under");
            return null;
        }

        return uid;
    }
}
