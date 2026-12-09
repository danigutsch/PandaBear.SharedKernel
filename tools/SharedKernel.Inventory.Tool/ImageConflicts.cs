namespace SharedKernel.Inventory.Tool;

/// <summary>Finds one image, a repository and a tag, that is pinned to different digests in different places: at most one of them is what the tag serves.</summary>
internal static class ImageConflicts
{
    /// <summary>Returns a failure message for each name that carries more than one digest.</summary>
    /// <param name="pinned">Each reference with the digest that it carries.</param>
    internal static IReadOnlyList<string> Find(IEnumerable<(ImageReference Reference, string Digest)> pinned)
        => pinned.Where(static entry => entry.Digest.Length > 0).GroupBy(static entry => entry.Reference.Name, StringComparer.Ordinal)
            .Where(static group => group.Select(static entry => entry.Digest).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(static group => $"CONFLICT {group.Key} is pinned to different digests: "
                + string.Join("; ", group.Select(static entry => $"{entry.Reference.File}:{entry.Reference.Line} pins {entry.Digest}")))
            .ToArray();
}
