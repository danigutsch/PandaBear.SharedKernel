using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.VictoriaMetrics;

/// <summary>Reads unambiguous finite values for an archive roster from an instant vector.</summary>
public static class ArchiveMetricSamples
{
    /// <summary>Returns the single native observation per declared archive, omitting absent series.</summary>
    /// <param name="data">Native VictoriaMetrics instant-query result data.</param>
    /// <param name="name">Name assigned to an unlabelled source.</param>
    /// <param name="label">Optional series label naming each archive.</param>
    /// <param name="required">Enabled archive entries for this producer.</param>
    /// <exception cref="ArgumentNullException">The roster is null.</exception>
    public static Result<IReadOnlyDictionary<string, double>> Read(JsonElement data, string name, string? label,
        IReadOnlySet<string> required)
    {
        ArgumentNullException.ThrowIfNull(required);
        try
        {
            if (data.GetProperty("resultType").GetString() != "vector")
            {
                return Invalid();
            }

            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var row in data.GetProperty("result").EnumerateArray())
            {
                var labels = row.GetProperty("metric");
                var key = label is null ? name : labels.GetProperty(label).GetString();
                if (labels.ValueKind != JsonValueKind.Object || key is null)
                {
                    return Invalid();
                }

                if (!required.Contains(key))
                {
                    continue;
                }

                if (MetricVector.Number(row) is not { } number || !row.GetProperty("value")[0].TryGetDouble(out var stamp)
                    || !double.IsFinite(stamp) || !values.TryAdd(key, number))
                {
                    return Invalid();
                }
            }

            return Result.Ok<IReadOnlyDictionary<string, double>>(values);
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return Invalid();
        }
    }

    private static Result<IReadOnlyDictionary<string, double>> Invalid() =>
        Result.Unavailable<IReadOnlyDictionary<string, double>>("The store did not return one finite observation per archive.");
}
