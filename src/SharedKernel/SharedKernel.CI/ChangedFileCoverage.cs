namespace SharedKernel.CI;

/// <summary>The coverage of the changed executable lines and conditions of one source file.</summary>
/// <param name="Path">The repository-relative path of the file.</param>
/// <param name="HitLines">The changed executable lines that a test executed.</param>
/// <param name="Lines">The changed executable lines.</param>
/// <param name="HitConditions">The covered conditions of the changed lines.</param>
/// <param name="Conditions">The conditions of the changed lines.</param>
/// <param name="UncoveredLines">The changed executable lines that no test executed, in ascending order.</param>
/// <param name="PartialConditions">The changed lines with an uncovered condition, in ascending order.</param>
internal sealed record ChangedFileCoverage(
    string Path, long HitLines, long Lines, long HitConditions, long Conditions, int[] UncoveredLines, PartialCondition[] PartialConditions)
{
    /// <summary>Gets the covered lines and conditions.</summary>
    public long Covered => HitLines + HitConditions;

    /// <summary>Gets the executable lines and conditions.</summary>
    public long Total => Lines + Conditions;

    /// <summary>Gets the uncovered lines and conditions.</summary>
    public long Uncovered => Total - Covered;

    /// <summary>
    /// Counts the executable lines and conditions at the changed line numbers that the merged reports list: each listed
    /// line counts once, plus its conditions.
    /// </summary>
    public static ChangedFileCoverage Measure(string path, IEnumerable<int> changedLines, IReadOnlyDictionary<int, LineCoverage> coverage)
    {
        long hitLines = 0;
        long lines = 0;
        long hitConditions = 0;
        long conditions = 0;
        var uncoveredLines = new List<int>();
        var partialConditions = new List<PartialCondition>();
        foreach (var number in changedLines.Order())
        {
            if (!coverage.TryGetValue(number, out var line))
            {
                continue;
            }

            lines++;
            conditions += line.Branches;
            hitConditions += line.CoveredBranches;
            if (line.Hit)
            {
                hitLines++;
            }
            else
            {
                uncoveredLines.Add(number);
            }

            if (line.CoveredBranches < line.Branches)
            {
                partialConditions.Add(new PartialCondition(number, line.CoveredBranches, line.Branches));
            }
        }

        return new ChangedFileCoverage(path, hitLines, lines, hitConditions, conditions, [.. uncoveredLines], [.. partialConditions]);
    }
}
