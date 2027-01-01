using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.CodeMetrics;

/// <summary>Evaluates inclusive absolute bounds on measured types and routines.</summary>
public static class MetricTargets
{
    /// <summary>Writes every violation and returns the CI gate exit status.</summary>
    /// <param name="reportPath">The report of a measurement.</param>
    /// <param name="targetPath">The file with the bounds.</param>
    /// <param name="outputPath">The file that receives the violations.</param>
    /// <param name="baselinePath">The file with the allowed violations, or <see langword="null"/> for none.</param>
    /// <param name="error">Receives a line for each violation, or the reason of a failure.</param>
    /// <returns>0 when every bound holds, 1 for violations, or 2 for an invalid input.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Check(string reportPath, string targetPath, string outputPath, string? baselinePath, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            using var policy = JsonDocument.Parse(BoundedReader.ReadAllBytes(targetPath, BoundedReader.ReportFileLimit));
            var limits = ReadLimits(policy.RootElement);
            var allowances = ReadAllowances(baselinePath);
            using var report = JsonDocument.Parse(BoundedReader.ReadAllBytes(reportPath, BoundedReader.ReportFileLimit));
            var violations = new JsonArray();
            foreach (var type in report.RootElement.EnumerateArray())
            {
                foreach (var limit in limits)
                {
                    foreach (var (row, symbol, file) in limit.Measurements(type))
                    {
                        Evaluate(row, symbol, file, limit);
                    }
                }
            }

            File.WriteAllText(outputPath, violations.ToJsonString());
            return violations.Count == 0 ? 0 : 1;

            void Evaluate(JsonElement row, string symbol, string? file, Limit limit)
            {
                var metric = row.GetProperty(limit.Metric);
                if (limit.Metric == "cohesion" && metric.ValueKind == JsonValueKind.Null)
                {
                    return;
                }

                decimal actual = metric.GetDecimal();
                bool allowed = allowances.TryGetValue((symbol, limit.Metric, file), out decimal prior);
                if ((actual < limit.Min && (!allowed || actual < prior)) || (actual > limit.Max && (!allowed || actual > prior)))
                {
                    violations.Add((JsonNode)new JsonObject
                    {
                        ["symbol"] = symbol,
                        ["file"] = file,
                        ["metric"] = limit.Metric,
                        ["actual"] = actual,
                        ["min"] = limit.Min,
                        ["max"] = limit.Max,
                    });
                    error.WriteLine(FormattableString.Invariant($"{symbol}: {limit.Metric} = {actual} violates configured bounds"));
                }
            }
        }
        catch (Exception failure) when (failure is JsonException or InvalidDataException or IOException or UnauthorizedAccessException
            or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            error.WriteLine(failure.Message);
            return 2;
        }
    }

    private static List<Limit> ReadLimits(JsonElement policy)
    {
        var limits = new List<Limit>();
        foreach (var entry in policy.EnumerateObject())
        {
            if (limits.Exists(limit => limit.Metric == entry.Name))
            {
                throw new InvalidDataException($"Repeated target for '{entry.Name}'.");
            }

            limits.Add(Limit.Parse(entry));
        }

        return limits.Count > 0 ? limits : throw new InvalidDataException("Specify at least one metric target.");
    }

    private static Dictionary<(string Symbol, string Metric, string? File), decimal> ReadAllowances(string? path)
    {
        var allowances = new Dictionary<(string, string, string?), decimal>();
        if (path is null)
        {
            return allowances;
        }

        using var baseline = JsonDocument.Parse(BoundedReader.ReadAllBytes(path, BoundedReader.ReportFileLimit));
        foreach (var row in baseline.RootElement.EnumerateArray())
        {
            var symbol = row.GetProperty("symbol").GetString();
            var metric = row.GetProperty("metric").GetString();
            var file = row.TryGetProperty("file", out var scope) ? scope.GetString() : null;
            decimal actual = row.GetProperty("actual").GetDecimal();
            if (string.IsNullOrEmpty(symbol) || string.IsNullOrEmpty(metric) || !allowances.TryAdd((symbol, metric, file), actual))
            {
                throw new InvalidDataException("Missing or repeated symbol and metric in the baseline.");
            }
        }

        return allowances;
    }

    /// <summary>Identifies the report scope and configured interval for one metric.</summary>
    private sealed record Limit(string Metric, bool Routine, decimal? Min, decimal? Max, int? MinMethods, bool StatefulOnly, string[] ExcludedPrefixes)
    {
        public static Limit Parse(JsonProperty entry)
        {
            bool routine = IsRoutineMetric(entry.Name);
            var options = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var option in entry.Value.EnumerateObject())
            {
                bool supported = option.Name is "min" or "max" || (routine && option.Name == "excludeFilePrefixes")
                    || (entry.Name == "cohesion" && option.Name is "minMethods" or "statefulOnly");
                if (!supported || !options.TryAdd(option.Name, option.Value))
                {
                    throw new InvalidDataException($"Invalid or repeated option '{option.Name}' for '{entry.Name}'.");
                }
            }

            decimal? min = options.TryGetValue("min", out var lower) ? lower.GetDecimal() : null;
            decimal? max = options.TryGetValue("max", out var upper) ? upper.GetDecimal() : null;
            int? minMethods = options.TryGetValue("minMethods", out var count) ? count.GetInt32() : null;
            bool stateful = options.TryGetValue("statefulOnly", out var filter) && filter.GetBoolean();
            if ((min is null && max is null) || min > max || minMethods < 0)
            {
                throw new InvalidDataException($"Invalid bounds for '{entry.Name}'.");
            }

            string[] prefixes = options.TryGetValue("excludeFilePrefixes", out var paths)
                ? paths.EnumerateArray().Select(ReadDirectoryPrefix).ToArray()
                : [];
            return new Limit(entry.Name, routine, min, max, minMethods, stateful, prefixes);
        }

        private static string ReadDirectoryPrefix(JsonElement value)
        {
            string? prefix = value.GetString();
            if (string.IsNullOrEmpty(prefix) || !prefix.EndsWith('/', StringComparison.Ordinal) || prefix.Contains('\\', StringComparison.Ordinal)
                || prefix[..^1].Split('/').Any(part => part is "" or "." or ".." || part.Contains(':', StringComparison.Ordinal)))
            {
                throw new InvalidDataException("Use project-relative directory prefixes with a trailing slash.");
            }

            return prefix;
        }

        private static bool IsRoutineMetric(string metric) => metric switch
        {
            "parameters" or "branchComplexity" or "cognitiveComplexity" or "sourceLines" => true,
            "coupling" or "methods" or "pairs" or "connected" or "cohesion" or "inheritanceDepth" or "directInterfaces" => false,
            _ => throw new InvalidDataException($"Unknown metric '{metric}'.")
        };

        private bool IsExcluded(string file) => ExcludedPrefixes.Any(prefix => file.StartsWith(prefix, StringComparison.Ordinal));

        public IEnumerable<(JsonElement Row, string Symbol, string? Scope)> Measurements(JsonElement type)
        {
            bool local = type.TryGetProperty("fileLocal", out var fileLocal)
                ? fileLocal.GetBoolean()
                : throw new InvalidDataException("A measured type has no fileLocal; check reports written by the measure command.");
            if (Routine)
            {
                foreach (var row in type.GetProperty("routines").EnumerateArray())
                {
                    if (ExcludedPrefixes.Length > 0 && IsExcluded(row.GetProperty("file").GetString()!))
                    {
                        continue;
                    }

                    yield return (row, row.GetProperty("name").GetString()!, local ? row.GetProperty("file").GetString() : null);
                }
            }
            else if ((MinMethods is null || type.GetProperty("methods").GetInt32() >= MinMethods)
                && (!StatefulOnly || type.GetProperty("stateful").GetBoolean()))
            {
                yield return (type, type.GetProperty("type").GetString()!, local ? SourceFile(type) : null);
            }
        }

        private static string SourceFile(JsonElement type) =>
            type.TryGetProperty("file", out var path) && path.GetString() is { Length: > 0 } file
                ? file
                : throw new InvalidDataException("A file-local measured type has no file; check reports written by the measure command.");
    }
}
