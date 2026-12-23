using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.InputNormalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>The normalized usage of every declared harness, and the harnesses that have none to show. Agent and model names come from the store, so they are escaped before they are printed.</summary>
internal sealed class AgentUsageReport
{
    private readonly string window;
    private readonly AgentUsageRow[] rows;
    private readonly string[] noData;
    private readonly string[] unmapped;

    /// <summary>Normalizes and orders the answers.</summary>
    /// <param name="window">The lookback.</param>
    /// <param name="harnesses">The declared harnesses.</param>
    /// <param name="answers">The native instant result for each harness, in the same order.</param>
    /// <exception cref="FormatException">An answer does not have the shape of a native instant result.</exception>
    public AgentUsageReport(string window, IReadOnlyList<AgentUsageHarness> harnesses, IReadOnlyList<JsonElement> answers)
    {
        this.window = window;
        var read = harnesses.Zip(answers, static (harness, answer) => (harness.Name, Series: MetricQueryOutput.Vector(answer).GetArrayLength(), Rows: AgentUsageRow.From(harness, answer))).ToArray();
        rows = [.. read.SelectMany(static item => item.Rows).OrderByDescending(static row => row.Output ?? -1)
            .ThenBy(static row => row.Harness, StringComparer.Ordinal).ThenBy(static row => row.Agent, StringComparer.Ordinal).ThenBy(static row => row.Model, StringComparer.Ordinal)];
        noData = [.. read.Where(static item => item.Series == 0).Select(static item => item.Name)];
        unmapped = [.. read.Where(static item => item.Series > 0 && item.Rows.Count == 0).Select(static item => item.Name)];
    }

    /// <summary>Renders the table, largest output first, and one line for each harness without rows.</summary>
    public IEnumerable<string> Lines()
    {
        if (rows.Length > 0)
        {
            var total = rows.Sum(static row => row.Output ?? 0);
            string[][] table =
            [
                ["harness", "agent", "model", .. AgentUsageHarness.NormalizedTypes, "output share"],
                .. rows.Select(row => (string[])[row.Harness, ControlCharacters.Escape(row.Agent), ControlCharacters.Escape(row.Model),
                    .. AgentUsageHarness.NormalizedTypes.Select(type => row.Count(type)?.ToString(CultureInfo.InvariantCulture) ?? "-"),
                    total > 0 && row.Output is { } output ? ((double)output / total * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "-"])
            ];
            var widths = Enumerable.Range(0, table[0].Length).Select(column => table.Max(line => line[column].Length)).ToArray();
            foreach (var line in table)
            {
                yield return string.Join("  ", line.Select((cell, column) => column < 3 ? cell.PadRight(widths[column]) : cell.PadLeft(widths[column])));
            }
        }

        foreach (var name in noData)
        {
            yield return name + ": no data in window";
        }

        foreach (var name in unmapped)
        {
            yield return name + ": data in window, but none of its token types is declared";
        }
    }

    /// <summary>Returns the same report as JSON; a count the store has no series for is <c>null</c>.</summary>
    public JsonObject Json() => new()
    {
        ["window"] = window,
        ["rows"] = new JsonArray([.. rows.Select(Row)]),
        ["noData"] = Names(noData),
        ["undeclaredTokenTypes"] = Names(unmapped)
    };

    private static JsonNode Row(AgentUsageRow row)
    {
        var node = new JsonObject { ["harness"] = row.Harness, ["agent"] = row.Agent, ["model"] = row.Model };
        foreach (var type in AgentUsageHarness.NormalizedTypes)
        {
            node[type] = row.Count(type);
        }

        return node;
    }

    private static JsonArray Names(string[] names) => new([.. names.Select(static name => (JsonNode?)JsonValue.Create(name))]);
}
