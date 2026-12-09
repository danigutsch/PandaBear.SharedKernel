using System.Net;
using System.Text.Json;
using SharedKernel.IO;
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
        if (!origin.IsAbsoluteUri || origin.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(origin.UserInfo)
            || !string.IsNullOrEmpty(origin.Query) || !string.IsNullOrEmpty(origin.Fragment))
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
        try
        {
            var url = new UriBuilder(origin) { Path = origin.AbsolutePath.TrimEnd('/') + "/api/v1/query", Query = "query=" + Uri.EscapeDataString(expression) }.Uri;
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Result.Forbidden<JsonElement>("Metrics authorization was refused.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Result.Unavailable<JsonElement>("The metrics query could not be completed.");
            }

            var bytes = await BoundedReader.ReadContent(response.Content, 2 * 1024 * 1024, token).ConfigureAwait(false);
            if (bytes is null)
            {
                return Result.Unavailable<JsonElement>("The metrics response exceeded the supported size.");
            }

            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.GetProperty("status").GetString() == "success" && root.TryGetProperty("data", out var data)
                && data.GetProperty("resultType").GetString() == "vector" && data.GetProperty("result") is { ValueKind: JsonValueKind.Array } vector)
            {
                return Result.Ok(vector.Clone());
            }
        }
        catch (OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return Result.Unavailable<JsonElement>("The metrics query timed out.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidOperationException or KeyNotFoundException or UriFormatException)
        {
            return Result.Unavailable<JsonElement>("The metrics query could not be completed.");
        }

        return Result.Unavailable<JsonElement>("The metrics store did not return an instant vector.");
    }
}
