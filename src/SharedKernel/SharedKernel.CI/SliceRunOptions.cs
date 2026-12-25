namespace SharedKernel.CI;

/// <summary>What <c>run</c> runs and how.</summary>
/// <param name="Slices">The slices to run; none runs every required slice of the plan.</param>
/// <param name="Configuration">The build configuration.</param>
/// <param name="Coverage">Whether to collect Cobertura coverage per test project and require a report from each.</param>
/// <param name="InstallPlaywright">Whether to install the Playwright browsers that the selected slices configure.</param>
/// <param name="PlaywrightDependencies">Whether to also install the browsers' operating system dependencies.</param>
/// <param name="ExcludeTraits">The <c>name=value</c> traits whose tests are left out of the test run, each as a <c>--filter-not-trait</c> argument.</param>
public sealed record SliceRunOptions(
    IReadOnlyList<string> Slices,
    string Configuration,
    bool Coverage,
    bool InstallPlaywright,
    bool PlaywrightDependencies,
    IReadOnlyList<string> ExcludeTraits)
{
    /// <summary>Gets whether coverage must be freshly built and collected for a matching Git index tree.</summary>
    public bool CoverageEvidence { get; init; }

    /// <summary>
    /// The shard of the one slice to run, as <c>index/count</c> counted from one, when the selection splits that slice
    /// into shards; <see langword="null"/> runs every selected test project of the slices.
    /// </summary>
    public string? Shard { get; init; }

    /// <summary>The directory, below the selection, that holds the evidence of the run: one for each set of slices and each shard.</summary>
    internal string ExecutionName => Slices.Count == 0 ? "execution" : "execution-" + SliceShards.Id(string.Join('+', Slices), Shard);

    /// <summary>Returns the test projects of <paramref name="planned"/> that the run covers: all of them, or those of <see cref="Shard"/>.</summary>
    internal string[] Projects(string root, IReadOnlyList<SliceSelection> planned, IReadOnlyList<SliceConfiguration> configured) =>
        SliceShards.Projects(root, planned, configured, Shard);
}
