namespace SharedKernel.CI;

/// <summary>A CI test slice: one matrix job that runs the selected test projects it lists.</summary>
/// <param name="Name">Lowercase letters and digits in hyphen-separated words; it names the job, the filter, and the output.</param>
/// <param name="Projects">The repository-relative test projects of the slice; only the default slice may list none.</param>
/// <param name="OpenApi">The OpenAPI targets that the slice generates before its tests run.</param>
/// <param name="Playwright">The Playwright browsers that the slice installs before its tests run.</param>
/// <param name="Service">The process that the slice starts before its tests run and stops after them.</param>
public sealed record SliceConfiguration(
    string Name,
    IReadOnlyList<string> Projects,
    IReadOnlyList<string>? OpenApi = null,
    PlaywrightConfiguration? Playwright = null,
    ServiceConfiguration? Service = null)
{
    /// <summary>
    /// The seconds of measured test time that one job of the slice runs, from <c>.config/test-durations.json</c>. A selection
    /// whose test projects have more is split into shards of about that size, each a job of its own. Without it the slice is
    /// one job.
    /// </summary>
    public int? ShardSeconds { get; init; }

    /// <summary>
    /// The label of the runner that the jobs of the slice run on instead of the runner of the other jobs, such as
    /// <c>windows-latest</c>. Such a slice repeats its test projects there: they also stay in the slice that runs them on
    /// the runner of the other jobs. Without it the slice runs there, and no other such slice lists its test projects.
    /// </summary>
    public string? Runner { get; init; }
}
