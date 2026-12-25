using System.Globalization;

namespace SharedKernel.CI;

/// <summary>Computes the mutation score of each config from the Stryker reports and checks it against its minimum.</summary>
internal static class MutationScore
{
    private const string ReportName = "mutation-report.json";

    private const string OutputDirectory = "/StrykerOutput/";

    /// <summary>
    /// Writes a Markdown table with the score of each config, then a line for each problem: a config without a report, a
    /// split config whose reports leave mutants out, a score below the minimum, or an exemption that matches no surviving
    /// mutant.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="mutation">The configured runs, minimum scores and exemption file.</param>
    /// <param name="reports">The directory that holds the reports, in any depth.</param>
    /// <param name="only">The one config file to check, or <see langword="null"/> for all of them.</param>
    /// <param name="output">Receives the table and the problems.</param>
    /// <returns>Whether there was no problem.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="only"/> is not configured, or the exemption file is invalid.</exception>
    public static async Task<bool> Verify(string root, MutationConfiguration mutation, string reports, string? only, TextWriter output)
    {
        var configFiles = mutation.ConfigFiles.Where(file => only is null || string.Equals(file, only, StringComparison.Ordinal)).ToArray();
        if (configFiles.Length == 0)
        {
            throw CiConfigurationFile.Invalid("--config names " + only + ", which is not in $.mutation.configFiles.");
        }

        var found = Directory.Exists(reports)
            ? Directory.EnumerateFiles(reports, ReportName, SearchOption.AllDirectories).Select(static file => file.Replace('\\', '/')).ToArray()
            : [];
        var exemptions = MutationExemptionFile.Read(root, mutation.Exemptions);
        var used = new HashSet<MutationExemption>();
        var seen = new List<MutationReport.Mutant>();
        var problems = new List<string>();
        await output.WriteLineAsync("| Config | Score | Minimum | Killed | Timeout | Survived | No coverage | Exempt | Static, not judged |").ConfigureAwait(false);
        await output.WriteLineAsync("| --- | --- | --- | --- | --- | --- | --- | --- | --- |").ConfigureAwait(false);
        foreach (var configFile in configFiles)
        {
            var shardFiles = MutationShards.Of(root, configFile, mutation.ShardSourceLines).SelectMany(static shard => shard).ToArray();
            var latest = Latest(found, configFile[..Math.Max(0, configFile.LastIndexOf('/', StringComparison.Ordinal))]);
            var minimum = mutation.MinimumScores is { } minimums && minimums.TryGetValue(configFile, out var value) ? value : (decimal?)null;
            var mutants = MutationReport.Merge(latest);

            // WHY: Every report of a shard lists every mutant, so a mutant that no report judged belongs to a shard that did not
            // finish. A whole run of a split config is one report that judges all of them.
            var unjudged = mutants.Count(mutant => mutant.IsOutsideRun && Array.Exists(shardFiles, file => IsFile(mutant.File, file)));
            if (latest.Length == 0 || unjudged > 0)
            {
                problems.Add(configFile + (latest.Length == 0 ? ": found no report." : ": " + Number(unjudged) + " mutants are in no report of a shard. A shard did not finish."));
                await output.WriteLineAsync("| `" + configFile + "` | no result | " + Percent(minimum) + " | | | | | | |").ConfigureAwait(false);
                continue;
            }

            seen.AddRange(mutants);
            var tally = Tally(mutants, exemptions, used);
            if (tally.Score < minimum)
            {
                problems.Add(configFile + ": the score " + Percent(tally.Score) + " is below the minimum " + Percent(minimum) + ".");
            }

            await output.WriteLineAsync(string.Join(" | ", "| `" + configFile + "`", Percent(tally.Score), Percent(minimum), Number(tally.Killed), Number(tally.Timeout), Number(tally.Survived), Number(tally.NoCoverage), Number(tally.Exempt), Number(tally.NotJudged)) + " |").ConfigureAwait(false);
        }

        // WHY: An exemption whose file no report covers cannot be judged, so only one whose file was mutated counts as unused.
        problems.AddRange(exemptions
            .Where(exemption => !used.Contains(exemption) && seen.Exists(mutant => IsFile(mutant.File, exemption.File)))
            .Select(static exemption => exemption.File + ": the exemption of " + exemption.Mutator + " `" + exemption.Original + "` matches no surviving mutant. Remove it."));
        foreach (var problem in problems)
        {
            await output.WriteLineAsync().ConfigureAwait(false);
            await output.WriteLineAsync(problem).ConfigureAwait(false);
        }

        return problems.Count == 0;
    }

    private static MutationTally Tally(IReadOnlyCollection<MutationReport.Mutant> mutants, IReadOnlyList<MutationExemption> exemptions, HashSet<MutationExemption> used)
    {
        // WHY: Stryker's MTP runner keeps one test host across mutants and a static initializer runs once in it, so the
        // result of a static mutant belongs to whichever static mutant the host met first.
        var judged = mutants.Where(static mutant => !mutant.IsStatic && mutant.Status is "Killed" or "Timeout" or "Survived" or "NoCoverage").ToArray();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var mutant in judged)
        {
            var matching = mutant.Status is "Survived" or "NoCoverage" ? exemptions.Where(exemption => Matches(mutant, exemption)).ToArray() : [];
            used.UnionWith(matching);
            var kind = matching.Length > 0 ? "Exempt" : mutant.Status;
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
        }

        return new MutationTally(
            counts.GetValueOrDefault("Killed"),
            counts.GetValueOrDefault("Timeout"),
            counts.GetValueOrDefault("Survived"),
            counts.GetValueOrDefault("NoCoverage"),
            counts.GetValueOrDefault("Exempt"),
            mutants.Count(static mutant => mutant.Status is not ("Ignored" or "CompileError")) - judged.Length);
    }

    private static bool Matches(MutationReport.Mutant mutant, MutationExemption exemption) =>
        IsFile(mutant.File, exemption.File) && exemption.Mutator == mutant.Mutator && exemption.Original == mutant.Original && exemption.Replacement == mutant.Replacement;

    private static bool IsFile(string reported, string file) =>
        reported == file || reported.EndsWith("/" + file, StringComparison.Ordinal);

    // The newest report of each run location: a shard job has its own location, and a local folder keeps earlier runs.
    private static string[] Latest(string[] reports, string directory) =>
        [.. reports
            .Where(report => report.Contains("/" + directory + OutputDirectory, StringComparison.Ordinal))
            .GroupBy(report => report[..report.IndexOf("/" + directory + OutputDirectory, StringComparison.Ordinal)], StringComparer.Ordinal)
            .Select(static location => location.Max(StringComparer.Ordinal)!)];

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Percent(decimal? value) => value is { } percent ? percent.ToString("0.00", CultureInfo.InvariantCulture) + "%" : "n/a";
}
