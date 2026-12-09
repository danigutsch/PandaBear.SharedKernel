using System.Globalization;
using System.Net;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.VictoriaMetrics;

/// <summary>One read-only VictoriaMetrics operation with its data encoded separately from the native route.</summary>
public sealed class MetricQuery
{
    private readonly string _path;
    private readonly string _query;

    private MetricQuery(string path, params (string Key, string? Value)[] parameters)
    {
        _path = path;
        _query = string.Join("&", parameters.Where(item => item.Value is not null)
            .Select(item => Uri.EscapeDataString(item.Key) + "=" + Uri.EscapeDataString(item.Value!)));
    }

    /// <summary>Reads an instant expression with an optional explicit staleness window.</summary>
    public static MetricQuery Instant(string expression, string? step = null) => new("query", ("query", expression), ("step", step));

    /// <summary>Reads samples for an expression across the selected interval.</summary>
    public static MetricQuery Range(string expression, string start, string end, string step) =>
        new("query_range", ("query", expression), ("start", start), ("end", end), ("step", step));

    /// <summary>Lists the label names present in the selected series.</summary>
    public static MetricQuery Labels(string? selector = null) => new("labels", ("match[]", selector));

    /// <summary>Lists the values of one label, optionally restricted to matching series.</summary>
    /// <exception cref="ArgumentException">The label is empty or a relative path segment.</exception>
    public static MetricQuery LabelValues(string label, string? selector = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        if (label is "." or "..")
        {
            throw new ArgumentException("Supply a label name.", nameof(label));
        }

        return new MetricQuery("label/" + Uri.EscapeDataString(label) + "/values", ("match[]", selector));
    }

    /// <summary>Lists the label sets of each matching series.</summary>
    public static MetricQuery Series(string selector) => new("series", ("match[]", selector));

    /// <summary>Reads series counts from the store's native TSDB diagnostic.</summary>
    public static MetricQuery Cardinality(int top, string? label = null) =>
        new("status/tsdb", ("topN", top.ToString(CultureInfo.InvariantCulture)), ("focusLabel", label));

    /// <summary>Reads the native data field. Client errors and unreachable stores have distinct statuses.</summary>
    /// <param name="client">The caller's HTTP client and transport policy.</param>
    /// <param name="origin">The site's HTTP or HTTPS VictoriaMetrics endpoint, optionally including its base path.</param>
    /// <param name="cancellationToken">Cancels the native read.</param>
    /// <exception cref="ArgumentNullException">The client or origin is null.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the read.</exception>
    public async Task<Result<JsonElement>> Read(HttpClient client, Uri origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(origin);
        if (!ValidOrigin(origin))
        {
            return Result.Invalid<JsonElement>("Invalid endpoint.", "origin", "Use HTTP or HTTPS without credentials, query or fragment.");
        }

        try
        {
            var url = new UriBuilder(origin) { Path = origin.AbsolutePath.TrimEnd('/') + "/api/v1/" + _path, Query = _query }.Uri;
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return Refused(response.StatusCode);
            }

            var bytes = await BoundedReader.ReadContent(response.Content, 2 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            if (bytes is not null)
            {
                using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                    && status.GetString() == "success" && root.TryGetProperty("data", out var data))
                {
                    return Result.Ok(data.Clone());
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Result.Unavailable<JsonElement>("The metrics query timed out.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or UriFormatException)
        {
            return Result.Unavailable<JsonElement>("The metrics query could not be completed.");
        }

        return Result.Unavailable<JsonElement>("The metrics store did not return a bounded successful response.");
    }

    /// <summary>Checks the transport and authority of a site metrics endpoint.</summary>
    internal static bool ValidOrigin(Uri value) => value.IsAbsoluteUri && value.Scheme is "http" or "https"
        && value.UserInfo.Length == 0 && value.Query.Length == 0 && value.Fragment.Length == 0;

    private static Result<JsonElement> Refused(HttpStatusCode code)
    {
        var detail = string.Create(CultureInfo.InvariantCulture, $"The metrics store answered HTTP {(int)code}.");
        return code switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => Result.Forbidden<JsonElement>(detail),
            >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => Result.Invalid<JsonElement>(detail, "query", detail),
            _ => Result.Unavailable<JsonElement>(detail)
        };
    }
}
