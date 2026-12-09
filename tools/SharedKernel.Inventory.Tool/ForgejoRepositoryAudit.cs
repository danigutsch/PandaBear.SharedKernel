namespace SharedKernel.Inventory.Tool;

/// <summary>What the override audit read for one repository and what it found.</summary>
/// <param name="Repository">The <c>owner/name</c> of the repository.</param>
/// <param name="Audited">How many merged pull requests were read.</param>
/// <param name="Since">The creation time of the branch protection rule, before which merges are not audited, or <see langword="null"/> when there is no rule.</param>
/// <param name="FirstReported">For each required context, when the repository first reported it on an audited merge, or <see langword="null"/> when it never did.</param>
/// <param name="Overrides">The merges that landed before every required context was green.</param>
internal sealed record ForgejoRepositoryAudit(string Repository, int Audited, DateTimeOffset? Since, IReadOnlyDictionary<string, DateTimeOffset?> FirstReported, IReadOnlyList<ForgejoMergeOverride> Overrides)
{
    /// <summary>Gets the overrides that no known override explains.</summary>
    internal IEnumerable<ForgejoMergeOverride> Unexplained => Overrides.Where(static found => !found.Acknowledged);

    /// <summary>Writes one line per finding, with the dates that a suppressed merge rests on.</summary>
    internal async Task Report(TextWriter output, CancellationToken ct)
    {
        foreach (var (context, first) in FirstReported)
        {
            await output.WriteLineAsync($"NOTE {Repository}: required context '{context}' first reported {Stamp(first)}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var found in Overrides)
        {
            var greens = string.Join(", ", found.NotGreen.Select(context => $"'{context}' green {Stamp(found.GreenAt[context])}"));
            var line = found.Acknowledged
                ? $"ACKNOWLEDGED {Repository}#{found.Pull}: merged {Stamp(found.MergedAt)} before required checks were green ({greens}){(found.Reason.Length > 0 ? $": {found.Reason}" : string.Empty)}"
                : $"OVERRIDE {Repository}#{found.Pull}: merged {Stamp(found.MergedAt)} before required checks were green ({greens}) and is not declared under knownOverrides";
            await output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }

        if (!Unexplained.Any())
        {
            await output.WriteLineAsync($"OK {Repository}: {Audited.ToString(System.Globalization.CultureInfo.InvariantCulture)} merge(s) audited since {(Since is null ? "the beginning" : Stamp(Since))}, none merged before required checks were green without an explanation".AsMemory(), ct).ConfigureAwait(false);
        }
    }

    private static string Stamp(DateTimeOffset? value) => value is null ? "never" : value.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
}
