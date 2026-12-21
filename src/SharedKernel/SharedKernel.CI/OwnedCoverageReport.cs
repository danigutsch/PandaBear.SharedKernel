namespace SharedKernel.CI;

/// <summary>The line coverage that <c>coverage verify</c> measures changed files against: every report, or, with <c>coverage.ownership</c>, only the reports of owning test projects.</summary>
/// <param name="Files">The line coverage of each source file, by repository-relative path.</param>
/// <param name="Incidental">
/// The changed lines that only non-owning test projects hit, by file. It is <see langword="null"/> without
/// <c>coverage.ownership</c>.
/// </param>
internal sealed record OwnedCoverageReport(Dictionary<string, Dictionary<int, LineCoverage>> Files, (string Path, int[] Lines)[]? Incidental)
{
    private string? MissingOwner { get; init; }

    /// <summary>
    /// Reads <paramref name="files"/>. Without <c>coverage.ownership</c> every report counts; with it, each changed file gets
    /// only the lines of the test projects that own it, and the changed lines that only other test projects hit are listed.
    /// </summary>
    /// <exception cref="InvalidDataException">A report is invalid or, with ownership, is not in a <c>&lt;test project&gt;/&lt;target framework&gt;</c> directory.</exception>
    public static OwnedCoverageReport Read(string root, string[] files, CoverageConfiguration coverage, Dictionary<string, HashSet<int>> changes, bool wholeRepository = false)
    {
        if (coverage.Ownership is not { } ownership)
        {
            return new OwnedCoverageReport(CoberturaReport.Read(root, files, coverage.Includes), null);
        }

        var byProject = CoberturaReport.ReadByTestProject(root, files, coverage.Includes);
        var report = new Dictionary<string, Dictionary<int, LineCoverage>>(StringComparer.Ordinal);
        var incidental = new List<(string Path, int[] Lines)>();
        string? missingOwner = null;
        foreach (var (path, changedLines) in changes.OrderBy(static change => change.Key, StringComparer.Ordinal))
        {
            var (owned, others, onlyOtherTargets) = Split(root, path, ownership, byProject, wholeRepository);
            if (onlyOtherTargets)
            {
                missingOwner ??= path;
            }

            if (owned is not null)
            {
                report.Add(path, owned);
            }

            var onlyOthers = (wholeRepository ? others : changedLines)
                .Where(number => others.Contains(number) && !(owned is not null && owned.TryGetValue(number, out var line) && line.Hit))
                .Order()
                .ToArray();
            if (onlyOthers.Length > 0)
            {
                incidental.Add((path, onlyOthers));
            }
        }

        return new OwnedCoverageReport(report, [.. incidental]) { MissingOwner = missingOwner };
    }

    /// <summary>Counts the selected executable lines and conditions, requiring verified symbol evidence for each file absent from the owners' reports.</summary>
    /// <exception cref="InvalidDataException">A source has no coverage report and its symbols do not establish that it has no executable code.</exception>
    public ChangedFileCoverage[] Measure(string root, Dictionary<string, HashSet<int>> changes, CoverageConfiguration coverage,
        string[] symbolFiles, bool wholeRepository, ref long covered, ref long total)
    {
        if (MissingOwner is { } pathWithoutOwner)
        {
            throw new InvalidDataException("The source file " + pathWithoutOwner + " has no owning test project that reports its executable lines observed in another target.");
        }

        // WHY: An empty class shell carries no executable line evidence for the source.
        var reported = wholeRepository ? Files.Where(static item => item.Value.Count > 0).ToDictionary(StringComparer.Ordinal) : Files;
        var documents = wholeRepository ? SymbolDocumentIndex.Read(root, changes.Keys.Except(reported.Keys), symbolFiles) : null;
        var counted = new List<ChangedFileCoverage>();
        foreach (var (path, changedLines) in changes.OrderBy(static change => change.Key, StringComparer.Ordinal))
        {
            if (reported.TryGetValue(path, out var lines))
            {
                var file = ChangedFileCoverage.Measure(path, wholeRepository ? lines.Keys : changedLines, lines);
                counted.Add(file);
                covered += file.Covered;
                total += file.Total;
                continue;
            }

            if (!PortableSymbols.HasOnlyNonExecutableCode(root, path, documents is null ? symbolFiles : documents[path]))
            {
                throw new InvalidDataException(Unreported(coverage, path));
            }
        }

        return CoverageDetails.Order(counted);
    }

    /// <summary>Returns the failure message for the changed source file <paramref name="path"/> that the measured reports do not list.</summary>
    public static string Unreported(CoverageConfiguration coverage, string path) => coverage.Ownership is null
        ? "The source file " + path + " is in no coverage report, and the symbols do not show it without executable code."
        : "The source file " + path + " has no owning test project that reports it, and the symbols do not show it without executable code.";

    /// <summary>
    /// Returns the merged lines of the test projects that own <paramref name="path"/>, or <see langword="null"/> when none
    /// reports it, and the lines that the other test projects hit.
    /// </summary>
    private static (Dictionary<int, LineCoverage>? Owned, HashSet<int> Others, bool OnlyOtherTargets) Split(
        string root, string path, CoverageOwnership ownership, Dictionary<string, Dictionary<string, Dictionary<int, LineCoverage>>> byProject, bool wholeRepository)
    {
        var sourceProject = TestOwnership.SourceProject(root, path);
        Dictionary<int, LineCoverage>? owned = null;
        var others = new HashSet<int>();
        var opportunities = wholeRepository ? new Dictionary<int, int>() : null;
        foreach (var (testProject, reports) in byProject.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
        {
            if (!reports.TryGetValue(path, out var lines))
            {
                continue;
            }

            if (!TestOwnership.Owns(ownership, testProject, path, sourceProject))
            {
                ReadNonOwner(lines, others, opportunities);
                continue;
            }

            owned ??= [];
            foreach (var (number, line) in lines)
            {
                owned.TryGetValue(number, out var previous);
                owned[number] = new LineCoverage(previous.Hit || line.Hit, Math.Max(previous.CoveredBranches, line.CoveredBranches), Math.Max(previous.Branches, line.Branches));
            }
        }

        if (owned is { Count: > 0 } && opportunities is not null)
        {
            foreach (var (number, branches) in opportunities)
            {
                owned.TryGetValue(number, out var previous);
                owned[number] = previous with { Branches = Math.Max(previous.Branches, branches) };
            }
        }

        return (owned, others, owned is not { Count: > 0 } && opportunities is { Count: > 0 });
    }

    private static void ReadNonOwner(Dictionary<int, LineCoverage> lines, HashSet<int> hits, Dictionary<int, int>? opportunities)
    {
        foreach (var (number, line) in lines)
        {
            if (line.Hit)
            {
                hits.Add(number);
            }

            // WHY: Targets can compile different code from the same source. Only owners supply covered counts.
            opportunities?[number] = Math.Max(opportunities.GetValueOrDefault(number), line.Branches);
        }
    }
}
