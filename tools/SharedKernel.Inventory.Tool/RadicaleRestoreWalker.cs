namespace SharedKernel.Inventory.Tool;

/// <summary>Walks a restored collections tree without following a link. Radicale's multifilesystem storage is the directory tree, and a collection is a directory that holds a properties file.</summary>
internal static class RadicaleRestoreWalker
{
    private const int MaximumDepth = 64;
    private static readonly string[] ItemSuffixes = [".ics", ".vcf"];

    /// <summary>Walks the tree and records every collection, item and failure.</summary>
    /// <param name="root">The restored collection root.</param>
    /// <param name="result">Receives what was found.</param>
    /// <param name="links">The links that the site declares and that are accepted without being followed.</param>
    /// <param name="ct">Cancels the walk.</param>
    public static async Task Walk(string root, RadicaleRestoreResult result, RadicaleLinkPolicy links, CancellationToken ct)
        => await Visit(new DirectoryInfo(root), string.Empty, 0, result, links, ct).ConfigureAwait(false);

    private static async Task Visit(DirectoryInfo directory, string rel, int depth, RadicaleRestoreResult result, RadicaleLinkPolicy policy, CancellationToken ct)
    {
        if (depth > MaximumDepth)
        {
            result.Failures.Add($"{rel}: nested deeper than {MaximumDepth} directories");
            return;
        }

        FileSystemInfo[] entries;
        try
        {
            entries = [.. directory.EnumerateFileSystemInfos().OrderBy(static entry => entry.Name, StringComparer.Ordinal)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result.Failures.Add($"{(rel.Length == 0 ? "." : rel)}: unreadable");
            return;
        }

        var links = entries.Where(static entry => entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList();
        foreach (var link in links.Where(link => !policy.Allows(link)))
        {
            result.Failures.Add($"{Join(rel, PlacementText.Clean(link.Name))}: is a symbolic link, which a restore is not followed through");
        }

        var plain = entries.Except(links).ToList();
        if (plain.FirstOrDefault(static entry => entry.Name == RadicaleProps.FileName) is { } props)
        {
            await Collection(rel.Length == 0 ? "." : rel, props, plain, result, ct).ConfigureAwait(false);
        }

        foreach (var child in plain.OfType<DirectoryInfo>())
        {
            await Visit(child, Join(rel, child.Name), depth + 1, result, policy, ct).ConfigureAwait(false);
        }
    }

    private static async Task Collection(string rel, FileSystemInfo props, List<FileSystemInfo> entries, RadicaleRestoreResult result, CancellationToken ct)
    {
        result.Collections.Add(rel);
        if (props is FileInfo)
        {
            await RadicaleProps.Check(props.FullName, rel, result.Failures, ct).ConfigureAwait(false);
        }
        else
        {
            result.Failures.Add($"{rel}/{RadicaleProps.FileName}: is not a regular file");
        }

        foreach (var item in entries.OfType<FileInfo>())
        {
            // WHY: The server's own siblings (.Radicale.props, .Radicale.cache, .Radicale.lock) and any filesystem noise are not items; reading them as
            // iCalendar would red a healthy tree.
            if (item.Name[0] == '.' || !ItemSuffixes.Contains(item.Extension, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Items++;
            if (await RadicaleItemCheck.Check(item.FullName, Join(rel == "." ? string.Empty : rel, PlacementText.Clean(item.Name)), result.Failures, ct).ConfigureAwait(false) is { } uid)
            {
                result.Uids.Add(uid);
            }
        }
    }

    private static string Join(string rel, string name) => rel.Length == 0 ? name : $"{rel}/{name}";
}
