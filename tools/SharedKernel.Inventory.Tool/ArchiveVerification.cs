using System.Globalization;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks each enabled archive against its own producer's completion, count and unfinished-attempt evidence.</summary>
internal sealed class ArchiveVerification(TextWriter output, TextWriter error)
{
    /// <summary>Reads the site-owned roster and independently checks the enabled producers.</summary>
    internal async Task<int> Run(VictoriaMetricsService service, string root, Func<string, string, Task<Result<JsonElement>>> query, CancellationToken token)
    {
        if (service.ArchiveChecks.Count == 0)
        {
            await error.WriteLineAsync("REJECTED: declare at least one archive check on the metrics store.".AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var exit = 0;
        foreach (var source in service.ArchiveChecks)
        {
            var roster = await MetricArchiveRosterFile.Read(root, source, token).ConfigureAwait(false);
            if (roster.IsFailure)
            {
                await error.WriteLineAsync($"REJECTED: {source.Name}: {roster.ErrorDetails.Detail}".AsMemory(), token).ConfigureAwait(false);
                exit = ToolExitCodes.NoResult;
            }
            else if (roster.Value.Count == 0)
            {
                await output.WriteLineAsync($"SKIP {source.Name}: no enabled archives.".AsMemory(), token).ConfigureAwait(false);
            }
            else
            {
                exit = Math.Max(exit, await Check(source, roster.Value, query, token).ConfigureAwait(false));
            }
        }

        return exit;
    }

    private async Task<int> Check(ArchiveMetricSource source, IReadOnlyList<string> names, Func<string, string, Task<Result<JsonElement>>> query, CancellationToken token)
    {
        var required = names.ToHashSet(StringComparer.Ordinal);
        var evidence = new List<IReadOnlyDictionary<string, double>>();
        var failed = 0;
        foreach (var expression in new[] { source.Age, source.Count, source.Unfinished }.OfType<string>())
        {
            var values = await query(expression, source.Step)
                .Bind(data => ArchiveMetricSamples.Read(data, source.Name, source.Roster.Label, required))
                .ConfigureAwait(false);
            if (values.IsFailure)
            {
                var code = values.Status == ResultStatus.Unavailable ? ToolExitCodes.NoResult : ToolExitCodes.Failed;
                await error.WriteLineAsync($"{(code == ToolExitCodes.NoResult ? "UNPROVEN" : "FAIL")} {source.Name}: {values.ErrorDetails.Detail}".AsMemory(), token).ConfigureAwait(false);
                failed = Math.Max(failed, code);
            }
            else
            {
                evidence.Add(values.Value);
            }
        }

        if (failed != 0)
        {
            return failed;
        }

        foreach (var name in names)
        {
            var age = Find(evidence[0], name);
            var count = Find(evidence[1], name);
            var unfinished = evidence.Count == 3 ? Find(evidence[2], name) : null;
            failed = Math.Max(failed, Report(name, source.MaxAgeSeconds, age, count, unfinished));
        }

        return failed;
    }

    private int Report(string name, int maximum, double? age, double? count, double? unfinished)
    {
        if (age < 0 || count < 0 || count.HasValue && Math.Truncate(count.Value) != count.Value)
        {
            error.WriteLine($"UNPROVEN {name}: invalid archive age or item count.");
            return ToolExitCodes.NoResult;
        }

        var issue = (age, count, unfinished) switch
        {
            (null, > 0, _) => string.Create(CultureInfo.InvariantCulture, $"{count:0} items are archived but there is no completion timestamp"),
            (null, _, _) => "no successful archive has been recorded",
            (_, _, > 0) => string.Create(CultureInfo.InvariantCulture, $"a later archive attempt started {unfinished:0}s after the last completion and never finished"),
            ({ } seconds, _, _) when seconds > maximum => string.Create(CultureInfo.InvariantCulture, $"the last successful archive is stale ({seconds:0}s old, limit {maximum}s)"),
            (_, null or 0, _) => "the archive is fresh but holds no items",
            _ => null
        };
        if (issue is not null)
        {
            error.WriteLine($"FAIL {name}: {issue}.");
            return 1;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"OK {name}: {count:0} archived items, last successful archive {age:0}s ago."));
        return 0;
    }

    private static double? Find(IReadOnlyDictionary<string, double> values, string name) =>
        values.TryGetValue(name, out var number) ? number : null;
}
