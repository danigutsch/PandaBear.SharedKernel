using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The running totals of every series, how much of the ledger they already hold, and the start time and instance every export repeats.
/// A cumulative counter has one start time for as long as its values are not reset, so both are kept with the totals instead of being taken from the process.
/// </summary>
internal sealed class AgentUsageTotals
{
    private AgentUsageTotals(long start, string instance)
    {
        Start = start;
        Instance = instance;
    }

    /// <summary>Gets when the totals were created, in nanoseconds since the Unix epoch.</summary>
    public long Start { get; }

    /// <summary>Gets the random identifier that tells this ledger's series from another machine's.</summary>
    public string Instance { get; }

    /// <summary>Gets or sets how many bytes of the ledger the totals hold.</summary>
    public long Offset { get; set; }

    /// <summary>Gets or sets how many lines of the ledger the totals hold.</summary>
    public long Lines { get; set; }

    /// <summary>Gets the count of each of <see cref="AgentUsageLine.Counters"/> for every series, in the order the series first appeared.</summary>
    public Dictionary<AgentUsageSeries, long[]> Series { get; } = [];

    /// <summary>Reads the totals file, or creates empty totals that start now when there is none.</summary>
    /// <param name="path">The totals file.</param>
    /// <param name="now">The current time in nanoseconds since the Unix epoch.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">The file is not a totals file. It is never taken for an empty one, because that would restart every counter from zero.</exception>
    public static async Task<AgentUsageTotals> Load(string path, long now, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            return new(now, Guid.NewGuid().ToString("D"));
        }

        try
        {
            var bytes = await BoundedReader.ReadFile(path, 16_777_216, ct).ConfigureAwait(false) ?? throw new FormatException();
            var root = JsonNode.Parse(bytes)!.AsObject();
            var totals = new AgentUsageTotals(Number(root["start"]), root["instance"]!.GetValue<string>()) { Offset = Number(root["offset"]), Lines = Number(root["lines"]) };
            foreach (var entry in root["series"]!.AsArray().Select(static node => node!.AsObject()))
            {
                var series = new AgentUsageSeries(entry["harness"]!.GetValue<string>(), entry["provider"]!.GetValue<string>(), entry["model"]!.GetValue<string>(), entry["agent"]?.GetValue<string>());
                totals.Series.Add(series, [.. AgentUsageLine.Counters.Select(counter => Number(entry[counter.Field]))]);
            }

            return totals;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException or ArgumentException or UnauthorizedAccessException or IOException)
        {
            throw new FormatException("The totals file is not readable.", ex);
        }
    }

    /// <summary>Adds one line to its series.</summary>
    /// <param name="line">The line.</param>
    public void Add(AgentUsageLine line)
    {
        if (!Series.TryGetValue(line.Series, out var counts))
        {
            Series.Add(line.Series, counts = new long[AgentUsageLine.Counters.Count]);
        }

        for (var index = 0; index < counts.Length; index++)
        {
            counts[index] = checked(counts[index] + line.Counts[index]);
        }
    }

    /// <summary>Replaces the totals file atomically, with owner-only permissions on Unix.</summary>
    /// <param name="path">The totals file.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Save(string path, CancellationToken ct)
    {
        var series = new JsonArray();
        foreach (var (key, counts) in Series)
        {
            var entry = new JsonObject { ["harness"] = key.Harness, ["provider"] = key.Provider, ["model"] = key.Model };
            if (key.Agent is not null)
            {
                entry["agent"] = key.Agent;
            }

            for (var index = 0; index < counts.Length; index++)
            {
                entry[AgentUsageLine.Counters[index].Field] = counts[index];
            }

            series.Add((JsonNode)entry);
        }

        var root = new JsonObject { ["version"] = 1, ["start"] = Start, ["instance"] = Instance, ["offset"] = Offset, ["lines"] = Lines, ["series"] = series };
        SecureFile.WriteAllText(path, root.ToJsonString(), overwrite: true, ct);
    }

    private static long Number(JsonNode? node) => node is JsonValue value && value.TryGetValue<long>(out var number) && number >= 0 ? number : throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"Not a count."));
}
