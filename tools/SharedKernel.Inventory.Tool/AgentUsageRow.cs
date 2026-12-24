using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>The tokens one agent of one harness spent on one model.</summary>
/// <param name="Harness">The declared harness name.</param>
/// <param name="Agent">The agent as the store has it, else the source of the request in parentheses, else <see cref="MainSession"/>.</param>
/// <param name="Model">The model as the store has it, or <see cref="UnknownModel"/>.</param>
/// <param name="Tokens">The count of each normalized token kind. A kind the store has no series for is absent, which is not a count of zero.</param>
internal sealed record AgentUsageRow(string Harness, string Agent, string Model, IReadOnlyDictionary<string, long> Tokens)
{
    /// <summary>Stands for the agent of a series that names neither an agent nor a source.</summary>
    public const string MainSession = "(main)";

    /// <summary>Stands for the model of a series that names none.</summary>
    public const string UnknownModel = "(unknown)";

    private const double LargestExactCount = 9_007_199_254_740_992;

    /// <summary>Gets the output tokens, or <see langword="null"/> when the store has no series for them.</summary>
    public long? Output => Count("output");

    /// <summary>Normalizes the answer to one harness's question. Token kinds the harness does not declare are left out.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="answer">The native instant result.</param>
    /// <exception cref="FormatException">The answer does not have the shape of a native instant result, or a sample is not a token count.</exception>
    public static IReadOnlyList<AgentUsageRow> From(AgentUsageHarness harness, JsonElement answer) =>
    [
        .. MetricQueryOutput.Vector(answer).EnumerateArray()
            .Select(sample => (
                Agent: Label(sample, harness.AgentLabel) ?? (Label(sample, harness.SourceLabel) is { } source ? $"({source})" : MainSession),
                Model: Label(sample, harness.ModelLabel) ?? UnknownModel,
                Type: harness.TokenTypes.GetValueOrDefault(Label(sample, harness.TokenTypeLabel) ?? ""),
                Count: Sample(sample)))
            .Where(static sample => sample.Type is not null)
            .GroupBy(static sample => (sample.Agent, sample.Model))
            .Select(group => new AgentUsageRow(harness.Name, group.Key.Agent, group.Key.Model,
                group.GroupBy(static sample => sample.Type!, StringComparer.Ordinal).ToDictionary(static type => type.Key, static type => type.Sum(static sample => sample.Count), StringComparer.Ordinal)))
    ];

    /// <summary>Returns the count of one normalized token kind, or <see langword="null"/> when the store has no series for it.</summary>
    /// <param name="type">One of <see cref="AgentUsageHarness.NormalizedTypes"/>.</param>
    public long? Count(string type) => Tokens.TryGetValue(type, out var count) ? count : null;

    private static string? Label(JsonElement sample, string? name)
        => name is not null && sample.GetProperty("metric").TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text ? text : null;

    private static long Sample(JsonElement sample)
        => MetricQueryOutput.Number(sample.GetProperty("value")[1].GetString() ?? throw new FormatException()) is var number and >= 0 and <= LargestExactCount
            ? (long)Math.Round(number) : throw new FormatException("A sample is not a token count.");
}
