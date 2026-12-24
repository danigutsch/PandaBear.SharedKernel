using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>One harness's token counters and the names it gives to the model, the agent and the kind of token.</summary>
/// <param name="Name">The name the report shows.</param>
/// <param name="Metric">The selector of the counter, or of all counters when each token kind has its own, narrowed by the declared label values.</param>
/// <param name="Function">The rollup function applied to the counter over the window, one of <see cref="Rollups"/>. It follows the temporality the harness exports with; the wrong one gives a wrong total without an error.</param>
/// <param name="ModelLabel">The label that holds the model.</param>
/// <param name="AgentLabel">The label that holds the agent, or <see langword="null"/> when the harness has none.</param>
/// <param name="SourceLabel">The label that says what sent a request, which names the series without an agent, or <see langword="null"/> when the harness has none.</param>
/// <param name="TokenTypeLabel">The label that holds the kind of token, which is <see cref="NameLabel"/> when each token kind has its own counter.</param>
/// <param name="TokenTypes">The harness's token kinds and the normalized kind each one counts as.</param>
internal sealed partial record AgentUsageHarness(string Name, string Metric, string Function, string ModelLabel, string? AgentLabel, string? SourceLabel, string TokenTypeLabel, IReadOnlyDictionary<string, string> TokenTypes)
{
    /// <summary>The normalized token kinds, in report order.</summary>
    public static readonly IReadOnlyList<string> NormalizedTypes = ["input", "output", "cacheRead", "cacheWrite"];

    /// <summary>The label that holds the name of a series' metric.</summary>
    private const string NameLabel = "__name__";

    /// <summary>The rollups that total a token counter: the first for delta samples, the others for cumulative ones.</summary>
    private static readonly string[] Rollups = ["sum_over_time", "increase", "increase_pure"];

    /// <summary>Reads one entry of <c>harnesses</c>. Everything that reaches a query is an identifier, so no declared value can change the query's shape.</summary>
    /// <param name="node">The entry.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    public static AgentUsageHarness Read(YamlValue node)
    {
        var fields = Fields(node, ["name", "function", "labels"], ["metric", "tokenTypes", "metrics", "match"]);
        var perKind = fields.TryGetValue("metrics", out var metrics);
        if (perKind == fields.ContainsKey("metric") || perKind == fields.ContainsKey("tokenTypes"))
        {
            throw new FormatException("A harness declares either metric and tokenTypes, or metrics.");
        }

        var labels = Fields(fields["labels"], perKind ? ["model"] : ["model", "tokenType"], ["agent", "source"]);
        var kinds = perKind ? Kinds(metrics!) : null;
        string[] matchers = [.. kinds is null ? [] : new[] { $"{NameLabel}=~\"{string.Join('|', kinds.Keys)}\"" }, .. fields.TryGetValue("match", out var match) ? Matchers(match) : []];
        return new(SmokeDeclaration.Identifier(fields["name"], "A harness name"),
            (kinds is null ? Matching(fields["metric"], MetricName(), "metric") : "") + (matchers.Length > 0 ? $"{{{string.Join(',', matchers)}}}" : ""),
            Rollup(fields["function"]),
            Matching(labels["model"], PlainName(), "labels.model"),
            labels.TryGetValue("agent", out var agent) ? Matching(agent, PlainName(), "labels.agent") : null,
            labels.TryGetValue("source", out var source) ? Matching(source, PlainName(), "labels.source") : null,
            kinds is null ? Matching(labels["tokenType"], PlainName(), "labels.tokenType") : NameLabel,
            kinds ?? Types(fields["tokenTypes"]));
    }

    /// <summary>Builds the question for one lookback.</summary>
    /// <param name="window">A lookback that <see cref="DrillQueries.ValidWindow"/> accepts.</param>
    public string Query(string window)
        => $"sum by ({string.Join(", ", new[] { AgentLabel, SourceLabel, ModelLabel, TokenTypeLabel }.OfType<string>())}) ({Function}({Metric}[{window}]){(TokenTypeLabel == NameLabel ? " keep_metric_names" : "")})";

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

    /// <summary>Reads <c>metrics</c>: the counter of each normalized token kind, keyed by counter in declared order.</summary>
    private static Dictionary<string, string> Kinds(YamlValue node)
    {
        var keys = node.Entries.Select(static entry => Text(entry.Key)).ToArray();
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (kind, metric) in Fields(node, keys))
        {
            if (!NormalizedTypes.Contains(kind) || !kinds.TryAdd(Matching(metric, MetricName(), "metrics." + kind), kind))
            {
                throw new FormatException($"metrics must give each of {string.Join(", ", NormalizedTypes)} at most one counter of its own.");
            }
        }

        return kinds.Count > 0 ? kinds : throw new FormatException("metrics must name at least one counter.");
    }

    /// <summary>Reads <c>match</c>: the label values every series of the harness has, as selector matchers.</summary>
    private static string[] Matchers(YamlValue node)
    {
        var keys = node.Entries.Select(static entry => Text(entry.Key)).ToArray();
        var matchers = Fields(node, keys).Select(static entry => PlainName().IsMatch(entry.Key) && Text(entry.Value) is { Length: <= 256 } value && LabelValue().IsMatch(value)
            ? $"{entry.Key}=\"{value}\"" : throw new FormatException("match must map label names to values of letters, digits, '_', '-' and '.'.")).ToArray();
        return matchers.Length > 0 ? matchers : throw new FormatException("match must name at least one label.");
    }

    [GeneratedRegex(@"\A[a-zA-Z0-9_.-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex LabelValue();

    [GeneratedRegex(@"\A[a-zA-Z_:][a-zA-Z0-9_:]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex MetricName();

    [GeneratedRegex(@"\A[a-zA-Z_][a-zA-Z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
