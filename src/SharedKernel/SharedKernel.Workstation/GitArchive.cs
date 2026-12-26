namespace SharedKernel.Workstation;

/// <summary>Removes the oldest versions of a Git configuration from its recovery directory.</summary>
internal static class GitArchive
{
    /// <summary>What an earlier configuration and an unused proposal start with. A version of another program that was put aside is never removed.</summary>
    private static readonly string[] Kinds = ["previous.", "proposal."];

    /// <summary>Keeps the newest versions. The caller has the lock, and no exchange is open.</summary>
    /// <param name="recovery">The recovery directory.</param>
    /// <param name="kept">How many versions stay.</param>
    /// <exception cref="IOException">A version cannot be removed.</exception>
    public static void Prune(string recovery, int kept)
    {
        var expired = Directory.EnumerateFiles(recovery)
            .Select(static path => (Path: path, Time: Time(Path.GetFileName(path))))
            .Where(static file => file.Time is not null)
            .OrderByDescending(static file => file.Time, StringComparer.Ordinal)
            .Skip(kept)
            .ToArray();
        foreach (var file in expired)
        {
            File.Delete(file.Path);
        }
    }

    /// <summary>Returns the identifier in a name, which starts with the time, or <see langword="null"/> for a file that is not removed.</summary>
    private static string? Time(string name)
    {
        var kind = Kinds.FirstOrDefault(kind => name.StartsWith(kind, StringComparison.Ordinal));
        return kind is not null && Guid.TryParseExact(name[kind.Length..], "N", out var id) && id.Version == 7 ? name[kind.Length..] : null;
    }
}
