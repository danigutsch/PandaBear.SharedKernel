namespace SharedKernel.CI;

/// <summary>The line coverage that <c>coverage verify</c> measures changed files against: every report, or, with <c>coverage.ownership</c>, only the reports of owning test projects.</summary>
/// <param name="Files">The line coverage of each source file, by repository-relative path.</param>
/// <param name="Incidental">
/// The changed lines that only non-owning test projects hit, by file. It is <see langword="null"/> without
/// <c>coverage.ownership</c>.
/// </param>
internal sealed record OwnedCoverageReport(Dictionary<string, Dictionary<int, LineCoverage>> Files, (string Path, int[] Lines)[]? Incidental)
{
    /// <summary>
    /// Reads <paramref name="files"/>. Without <c>coverage.ownership</c> every report counts; with it, each changed file gets
    /// only the lines of the test projects that own it, and the changed lines that only other test projects hit are listed.
    /// </summary>
    /// <exception cref="InvalidDataException">A report is invalid or, with ownership, is not in a <c>&lt;test project&gt;/&lt;target framework&gt;</c> directory.</exception>
    public static OwnedCoverageReport Read(string root, string[] files, CoverageConfiguration coverage, Dictionary<string, HashSet<int>> changes)
    {
        if (coverage.Ownership is not { } ownership)
        {
            return new OwnedCoverageReport(CoberturaReport.Read(root, files, coverage.Includes), null);
        }

        var byProject = CoberturaReport.ReadByTestProject(root, files, coverage.Includes);
        var report = new Dictionary<string, Dictionary<int, LineCoverage>>(StringComparer.Ordinal);
        var incidental = new List<(string Path, int[] Lines)>();
        foreach (var (path, changedLines) in changes.OrderBy(static change => change.Key, StringComparer.Ordinal))
        {
            var (owned, others) = Split(root, path, ownership, byProject);
            if (owned is not null)
            {
                report.Add(path, owned);
            }

            var onlyOthers = changedLines
                .Where(number => others.Contains(number) && !(owned is not null && owned.TryGetValue(number, out var line) && line.Hit))
                .Order()
                .ToArray();
            if (onlyOthers.Length > 0)
            {
                incidental.Add((path, onlyOthers));
            }
        }

        return new OwnedCoverageReport(report, [.. incidental]);
    }

    /// <summary>Returns the failure message for the changed source file <paramref name="path"/> that the measured reports do not list.</summary>
    public static string Unreported(CoverageConfiguration coverage, string path) => coverage.Ownership is null
        ? "The changed source file " + path + " is in no coverage report, and the symbols do not show it without executable code."
        : "The changed source file " + path + " has no owning test project that reports it, and the symbols do not show it without executable code.";

    /// <summary>
    /// Returns the merged lines of the test projects that own <paramref name="path"/>, or <see langword="null"/> when none
    /// reports it, and the lines that the other test projects hit.
    /// </summary>
    private static (Dictionary<int, LineCoverage>? Owned, HashSet<int> Others) Split(
        string root, string path, CoverageOwnership ownership, Dictionary<string, Dictionary<string, Dictionary<int, LineCoverage>>> byProject)
    {
        var sourceProject = TestOwnership.SourceProject(root, path);
        Dictionary<int, LineCoverage>? owned = null;
        var others = new HashSet<int>();
        foreach (var (testProject, reports) in byProject.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            if (!reports.TryGetValue(path, out var lines))
            {
                continue;
            }

            if (!TestOwnership.Owns(ownership, testProject, path, sourceProject))
            {
                others.UnionWith(lines.Where(static line => line.Value.Hit).Select(static line => line.Key));
                continue;
            }

            owned ??= [];
            foreach (var (number, line) in lines)
            {
                owned.TryGetValue(number, out var previous);
                owned[number] = new LineCoverage(previous.Hit || line.Hit, Math.Max(previous.CoveredBranches, line.CoveredBranches), Math.Max(previous.Branches, line.Branches));
            }
        }

        return (owned, others);
    }
}
