namespace SharedKernel.CI;

/// <summary>The Stryker.NET runs of <c>run-mutation-tests</c> and the scores that <c>verify-mutation-score</c> requires of them.</summary>
/// <param name="StrykerVersion">The exact <c>dotnet-stryker</c> package version that the command installs and runs.</param>
/// <param name="ConfigFiles">Repository-relative Stryker config files, run in order from their directories.</param>
/// <param name="ShardSourceLines">
/// The number of source lines that one job mutates. A config whose project has more is split into shards of about that size.
/// Without it no config is split.
/// </param>
/// <param name="MinimumScores">The lowest score, in percent, that each named entry of <paramref name="ConfigFiles"/> may have.</param>
/// <param name="Exemptions">The repository-relative JSON file that lists the mutants that need no killing, each with its reason.</param>
public sealed record MutationConfiguration(
    string StrykerVersion,
    IReadOnlyList<string> ConfigFiles,
    int? ShardSourceLines = null,
    IReadOnlyDictionary<string, decimal>? MinimumScores = null,
    string? Exemptions = null);
