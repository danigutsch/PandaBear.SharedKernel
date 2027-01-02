using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends the running totals of agent usage to an OTLP metrics address as protobuf.</summary>
internal static class AgentUsageOtlp
{
    /// <summary>Encodes every total as an OTLP export request: one resource for each harness, one cumulative sum for each token counter.</summary>
    /// <param name="totals">The running totals.</param>
    /// <param name="now">The time of the export, in nanoseconds since the Unix epoch.</param>
    public static byte[] Request(AgentUsageTotals totals, long now)
        => [.. totals.Series.GroupBy(static series => series.Key.Harness, StringComparer.Ordinal).SelectMany(harness => OtlpSums.Resource(
            [new("service.name", harness.Key), new("service.instance.id", totals.Instance)], "SharedKernel.AgentUsage",
            AgentUsageLine.Counters.Select((counter, index) => OtlpSums.Metric(counter.Metric, "{token}", harness.Select(series => OtlpSums.Point(Attributes(series.Key), totals.Start, now, series.Value[index]))))))];

    private static IEnumerable<KeyValuePair<string, string>> Attributes(AgentUsageSeries series)
    {
        yield return new("gen_ai.operation.name", "chat");
        yield return new("gen_ai.provider.name", series.Provider);
        yield return new("gen_ai.request.model", series.Model);
        if (series.Agent is not null)
        {
            yield return new("gen_ai.agent.name", series.Agent);
        }

        yield return new("gen_ai.token.modality", "unknown");
    }

    /// <summary>Posts the request and returns why it was not accepted, or <see langword="null"/> when the endpoint accepted it.</summary>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
    /// <param name="url">The OTLP metrics address.</param>
    /// <param name="login">The header that signs in, or <see langword="null"/> for an address without a login.</param>
    /// <param name="body">The encoded request.</param>
    /// <param name="deadline">The deadline of the request.</param>
    /// <param name="ct">Cancels the request.</param>
    public static async Task<string?> Send(Func<HttpMessageHandler>? openTransport, Uri url, AuthenticationHeaderValue? login, byte[] body, TimeSpan deadline, CancellationToken ct)
    {
        try
        {
            using var http = OperatorHttp.Client(openTransport ?? OperatorHttp.Handler);
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/x-protobuf") } } };
            request.Headers.Authorization = login;
            return await OperatorHttp.Send(http, request, deadline, static _ => null, static (response, _) => response.IsSuccessStatusCode ? null : FormattableString.Invariant($"the endpoint answered HTTP {(int)response.StatusCode}"), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            return ex is OperationCanceledException ? "the endpoint did not answer in time" : "the endpoint could not be reached";
        }
    }
}
