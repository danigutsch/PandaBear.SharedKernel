namespace SharedKernel.Repositories;

/// <summary>A file in the raw output of a Git comparison.</summary>
/// <param name="OldMode">The mode before, or zeros.</param>
/// <param name="OldObject">The object before, or zeros.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Path">The path.</param>
internal sealed record RawChange(string OldMode, string OldObject, GitChangeKind Kind, string Path)
{
    /// <summary>Reads output that <c>--raw -z --no-renames</c> wrote.</summary>
    /// <param name="text">The output.</param>
    /// <returns>The files.</returns>
    /// <exception cref="InvalidOperationException">A name is not valid UTF-8.</exception>
    public static IEnumerable<RawChange> Parse(string text)
    {
        var parts = text.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index + 1 < parts.Length; index += 2)
        {
            // WHY: Git's raw diff format is ":<old mode> <new mode> <old object> <new object> <status>"
            var fields = parts[index].TrimStart(':').Split(' ');
            var kind = fields[4] switch { "A" => GitChangeKind.Added, "D" => GitChangeKind.Deleted, _ => GitChangeKind.Modified };
            yield return new RawChange(fields[0], fields[2], kind, GitPath.Require(parts[index + 1]));
        }
    }
}
