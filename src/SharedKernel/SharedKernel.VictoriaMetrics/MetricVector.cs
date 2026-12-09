using System.Globalization;
using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.VictoriaMetrics;

/// <summary>Pairs each measurement with the timestamp of precisely the same labeled series.</summary>
internal static class MetricVector
{
    /// <summary>Returns no evidence for an absent, ambiguous, or non-finite signal.</summary>
    internal static Result<IReadOnlyDictionary<string, MetricSample?>> Join(IEnumerable<string> names, JsonElement values, JsonElement timestamps)
    {
        try
        {
            var measurements = Group(values);
            var times = Group(timestamps);
            var result = new Dictionary<string, MetricSample?>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                result.Add(name, Sample(measurements[name], times[name]));
            }

            return Result.Ok<IReadOnlyDictionary<string, MetricSample?>>(result);
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return Result.Unavailable<IReadOnlyDictionary<string, MetricSample?>>("The metrics store returned an invalid series.");
        }
    }

    private static ILookup<string?, JsonElement> Group(JsonElement rows) =>
        rows.EnumerateArray().ToLookup(row =>
            row.TryGetProperty("metric", out var labels) && labels.TryGetProperty("observation_signal", out var signal)
                ? signal.GetString() : null, StringComparer.Ordinal);

    private static MetricSample? Sample(IEnumerable<JsonElement> measurements, IEnumerable<JsonElement> timestamps)
    {
        var values = measurements.Take(2).ToArray();
        if (values is not [var measured])
        {
            return null;
        }

        var labels = measured.GetProperty("metric");
        var times = timestamps.Where(row => JsonElement.DeepEquals(row.GetProperty("metric"), labels)).Take(2).ToArray();
        return times is [var timestamp] && Number(measured) is { } value && Number(timestamp) is { } seconds
            ? new MetricSample(value, seconds) : null;
    }

    /// <summary>Reads a finite native measurement from its timestamp and value pair.</summary>
    internal static double? Number(JsonElement row)
    {
        var pair = row.GetProperty("value");
        if (pair.GetArrayLength() != 2)
        {
            return null;
        }

        return double.TryParse(pair[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;
    }
}
