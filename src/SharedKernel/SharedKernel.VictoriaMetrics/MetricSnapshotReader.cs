using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.VictoriaMetrics;

/// <summary>Reads unambiguous VictoriaMetrics signals and their independently queried source timestamps.</summary>
public static class MetricSnapshotReader
{
    /// <summary>Checks that a query set has 1 to 128 named, nonempty selectors.</summary>
    /// <param name="selectors">The site's signal names and MetricsQL expressions.</param>
    /// <returns>Whether the set can be rendered as named native queries.</returns>
    /// <exception cref="ArgumentNullException">The selectors are null.</exception>
    public static bool ValidSelectors(IReadOnlyDictionary<string, string> selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        return selectors.Count is > 0 and <= 128 && selectors.All(item => ValidName(item.Key) && !string.IsNullOrWhiteSpace(item.Value));
    }

    /// <summary>Reads a named signal set using the native instant query API.</summary>
    /// <param name="client">Site HTTP transport with its authentication, timeout and redirect policy.</param>
    /// <param name="origin">HTTP or HTTPS origin of the native query endpoint.</param>
    /// <param name="selectors">Signal names and the reviewed MetricsQL selector for each.</param>
    /// <param name="cancellationToken">Cancellation of both requests.</param>
    /// <returns>One optional sample per declared signal, or a content-free transport diagnostic.</returns>
    /// <exception cref="ArgumentNullException">The client, origin or selectors are null.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the observation.</exception>
    public static async Task<Result<IReadOnlyDictionary<string, MetricSample?>>> Read(HttpClient client, Uri origin, IReadOnlyDictionary<string, string> selectors, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(selectors);
        cancellationToken.ThrowIfCancellationRequested();
        if (!MetricQuery.ValidOrigin(origin))
        {
            return Result.Error<IReadOnlyDictionary<string, MetricSample?>>("Supply a metrics endpoint without user information, query or fragment.");
        }

        if (!ValidSelectors(selectors))
        {
            return Result.Error<IReadOnlyDictionary<string, MetricSample?>>("Supply a named set of metrics selectors.");
        }

        var signals = selectors.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
        var values = await Query(client, origin, Expression(signals, false), cancellationToken).ConfigureAwait(false);
        if (values.TryGetError(out var invalidValues))
        {
            return Result<IReadOnlyDictionary<string, MetricSample?>>.FromError(invalidValues);
        }

        var timestamps = await Query(client, origin, Expression(signals, true), cancellationToken).ConfigureAwait(false);
        if (timestamps.TryGetError(out var invalidTimes))
        {
            return Result<IReadOnlyDictionary<string, MetricSample?>>.FromError(invalidTimes);
        }

        return MetricVector.Join(signals.Select(pair => pair.Key), values.Value, timestamps.Value);
    }

    /// <summary>Checks an observation name for use in selectors and health rules.</summary>
    internal static bool ValidName(string name) =>
        name is { Length: > 0 and <= 128 } && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static string Expression(KeyValuePair<string, string>[] signals, bool timestamps)
    {
        return string.Join(" or ", signals.Select(item =>
        {
            var expression = timestamps ? "timestamp(" + item.Value + ") keep_metric_names" : item.Value;
            return "label_set(" + expression + ", \"observation_signal\", \"" + item.Key + "\")";
        }));
    }

    private static async Task<Result<JsonElement>> Query(HttpClient client, Uri origin, string expression, CancellationToken token)
    {
        var response = await MetricQuery.Instant(expression).Read(client, origin, token).ConfigureAwait(false);
        if (response.IsFailure)
        {
            return response.Status == ResultStatus.Forbidden ? Result.Forbidden<JsonElement>("Metrics authorization was refused.")
                : Result.Unavailable<JsonElement>("The metrics query could not be completed.");
        }

        var data = response.Value;
        if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("resultType", out var type) && type.ValueKind == JsonValueKind.String
            && type.GetString() == "vector" && data.TryGetProperty("result", out var vector) && vector.ValueKind == JsonValueKind.Array)
        {
            return Result.Ok(vector);
        }

        return Result.Unavailable<JsonElement>("The metrics store did not return an instant vector.");
    }
}
