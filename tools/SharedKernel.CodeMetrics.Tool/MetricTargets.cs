using System.Text.Json;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Evaluates inclusive absolute bounds on measured types and routines.</summary>
internal static class MetricTargets
{
    /// <summary>Writes every violation and returns the CI gate exit status.</summary>
    internal static int Check(string reportPath, string targetPath, string outputPath)
    {
        try
        {
            using var policy = JsonDocument.Parse(File.ReadAllBytes(targetPath));
            var limits = ReadLimits(policy.RootElement);
            using var report = JsonDocument.Parse(File.ReadAllBytes(reportPath));
            var violations = new List<object>();
            foreach (var type in report.RootElement.EnumerateArray())
            {
                var typeName = type.GetProperty("type").GetString();
                foreach (var limit in limits)
                {
                    if (limit.Routine)
                    {
                        foreach (var routine in type.GetProperty("routines").EnumerateArray())
                        {
                            Evaluate(routine, routine.GetProperty("name").GetString(), limit);
                        }
                    }
                    else
                    {
                        Evaluate(type, typeName, limit);
                    }
                }
            }

            File.WriteAllText(outputPath, JsonSerializer.Serialize(violations));
            return violations.Count == 0 ? 0 : 1;

            void Evaluate(JsonElement row, string? symbol, Limit limit)
            {
                var metric = row.GetProperty(limit.Metric);
                if (limit.Metric == "cohesion" && metric.ValueKind == JsonValueKind.Null)
                {
                    return;
                }

                decimal actual = metric.GetDecimal();
                if (actual < limit.Min || actual > limit.Max)
                {
                    violations.Add(new { symbol, metric = limit.Metric, actual, min = limit.Min, max = limit.Max });
                    Console.Error.WriteLine(FormattableString.Invariant($"{symbol}: {limit.Metric} = {actual} violates configured bounds"));
                }
            }
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or IOException or UnauthorizedAccessException
            or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static List<Limit> ReadLimits(JsonElement policy)
    {
        var limits = new List<Limit>();
        foreach (var entry in policy.EnumerateObject())
        {
            bool routine = entry.Name switch
            {
                "parameters" or "branchComplexity" or "cognitiveComplexity" or "sourceLines" => true,
                "coupling" or "methods" or "pairs" or "connected" or "cohesion" or "inheritanceDepth" or "directInterfaces" => false,
                _ => throw new InvalidDataException($"Unknown metric '{entry.Name}'.")
            };
            decimal? min = null;
            decimal? max = null;
            foreach (var bound in entry.Value.EnumerateObject())
            {
                switch (bound.Name)
                {
                    case "min" when min is null:
                        min = bound.Value.GetDecimal();
                        break;
                    case "max" when max is null:
                        max = bound.Value.GetDecimal();
                        break;
                    default:
                        throw new InvalidDataException($"Invalid or repeated bound '{bound.Name}' for '{entry.Name}'.");
                }
            }

            if ((min is null && max is null) || min > max || limits.Exists(limit => limit.Metric == entry.Name))
            {
                throw new InvalidDataException($"Invalid or repeated target for '{entry.Name}'.");
            }

            limits.Add(new Limit(entry.Name, routine, min, max));
        }

        return limits.Count > 0 ? limits : throw new InvalidDataException("Specify at least one metric target.");
    }

    /// <summary>Identifies the report scope and configured interval for one metric.</summary>
    private sealed record Limit(string Metric, bool Routine, decimal? Min, decimal? Max);
}
