using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>One harness's token counter and the names it gives to the model, the agent and the kind of token.</summary>
/// <param name="Name">The name the report shows.</param>
/// <param name="Metric">The counter.</param>
/// <param name="Function">The rollup function applied to the counter over the window, one of <see cref="Rollups"/>. It follows the temporality the harness exports with; the wrong one gives a wrong total without an error.</param>
/// <param name="ModelLabel">The label that holds the model.</param>
/// <param name="AgentLabel">The label that holds the agent, or <see langword="null"/> when the harness has none.</param>
/// <param name="SourceLabel">The label that says what sent a request, which names the series without an agent, or <see langword="null"/> when the harness has none.</param>
/// <param name="TokenTypeLabel">The label that holds the kind of token.</param>
/// <param name="TokenTypes">The harness's token kinds and the normalized kind each one counts as.</param>
internal sealed partial record AgentUsageHarness(string Name, string Metric, string Function, string ModelLabel, string? AgentLabel, string? SourceLabel, string TokenTypeLabel, IReadOnlyDictionary<string, string> TokenTypes)
{
    /// <summary>The normalized token kinds, in report order.</summary>
    public static readonly IReadOnlyList<string> NormalizedTypes = ["input", "output", "cacheRead", "cacheWrite"];

    /// <summary>The rollups that total a token counter: the first for delta samples, the others for cumulative ones.</summary>
    private static readonly string[] Rollups = ["sum_over_time", "increase", "increase_pure"];

    /// <summary>Reads one entry of <c>harnesses</c>. Everything that reaches a query is an identifier, so no declared value can change the query's shape.</summary>
    /// <param name="node">The entry.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    public static AgentUsageHarness Read(YamlValue node)
    {
        var fields = Fields(node, "name", "metric", "function", "labels", "tokenTypes");
        var labels = Fields(fields["labels"], ["model", "tokenType"], ["agent", "source"]);
        return new(SmokeDeclaration.Identifier(fields["name"], "A harness name"),
            Matching(fields["metric"], MetricName(), "metric"),
            Rollup(fields["function"]),
            Matching(labels["model"], PlainName(), "labels.model"),
            labels.TryGetValue("agent", out var agent) ? Matching(agent, PlainName(), "labels.agent") : null,
            labels.TryGetValue("source", out var source) ? Matching(source, PlainName(), "labels.source") : null,
            Matching(labels["tokenType"], PlainName(), "labels.tokenType"),
            Types(fields["tokenTypes"]));
    }

    /// <summary>Builds the question for one lookback.</summary>
    /// <param name="window">A lookback that <see cref="DrillQueries.ValidWindow"/> accepts.</param>
    public string Query(string window)
        => $"sum by ({string.Join(", ", new[] { AgentLabel, SourceLabel, ModelLabel, TokenTypeLabel }.OfType<string>())}) ({Function}({Metric}[{window}]))";

    private static string Matching(YamlValue value, Regex pattern, string what)
        => Text(value) is { Length: <= 256 } text && pattern.IsMatch(text) ? text : throw new FormatException($"{what} must be an identifier of letters, digits and '_' that does not start with a digit.");

    private static string Rollup(YamlValue value)
        => Text(value) is var text && Rollups.Contains(text) ? text : throw new FormatException($"function must be one of {string.Join(", ", Rollups)}.");

    private static Dictionary<string, string> Types(YamlValue node)
    {
        var keys = node.Entries.Select(static entry => Text(entry.Key)).ToArray();
        var types = Fields(node, keys).ToDictionary(static entry => entry.Key, static entry => Text(entry.Value), StringComparer.Ordinal);
        return types.Count > 0 && types.Values.All(NormalizedTypes.Contains)
            ? types : throw new FormatException($"tokenTypes must map at least one token type to {string.Join(", ", NormalizedTypes)}.");
    }

    [GeneratedRegex(@"\A[a-zA-Z_:][a-zA-Z0-9_:]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex MetricName();

    [GeneratedRegex(@"\A[a-zA-Z_][a-zA-Z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
