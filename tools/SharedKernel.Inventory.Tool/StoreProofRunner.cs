using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Asks a metrics store the declared questions through the tool's metrics query client and judges each answer; an answer with no series proves nothing.</summary>
internal static class StoreProofRunner
{
    /// <summary>Runs every declared query and adds one verdict per query. A store that cannot be reached leaves the remaining queries unproven without asking again.</summary>
    /// <param name="proofs">The declared section.</param>
    /// <param name="transport">The HTTP transport; it is not disposed here.</param>
    /// <param name="readSecret">Reads one environment variable.</param>
    /// <param name="deadline">The deadline of each request.</param>
    /// <param name="report">Receives the verdicts.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task Run(StoreProofs proofs, HttpMessageHandler transport, Func<string, string?> readSecret, TimeSpan deadline, SmokeReport report, CancellationToken ct)
    {
        using var client = new HttpClient(transport, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        if (proofs.BearerRef is { } reference)
        {
            var bearer = SmokeSecret.Read(readSecret, reference)?.Trim();
            if (bearer is null || bearer.Length == 0 || bearer.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c)))
            {
                await report.Add(SmokeVerdict.Fail($"UNPROVEN: the store proofs were never run: the variable {reference} is not set, is a placeholder or is not a usable bearer credential")).ConfigureAwait(false);
                return;
            }

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        string? unavailable = null;
        foreach (var proof in proofs.Proofs)
        {
            if (unavailable is not null)
            {
                await report.Add(SmokeVerdict.Fail($"UNPROVEN: store proof '{proof.Name}' was not asked: {unavailable}")).ConfigureAwait(false);
                continue;
            }

            var read = await Read(client, proofs.Store, proof, deadline, ct).ConfigureAwait(false);
            if (read.IsFailure && read.Status == ResultStatus.Unavailable)
            {
                unavailable = read.ErrorDetails.Detail;
            }

            await report.Add(read.IsFailure ? SmokeVerdict.Fail($"UNPROVEN: store proof '{proof.Name}': {read.ErrorDetails.Detail}") : Judge(proof, read.Value)).ConfigureAwait(false);
        }
    }

    private static async Task<Result<JsonElement>> Read(HttpClient client, Uri store, StoreProof proof, TimeSpan deadline, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            return await MetricQuery.Instant(proof.Query).Read(client, store, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Result.Unavailable<JsonElement>("The metrics query timed out.");
        }
    }

    private static SmokeVerdict Judge(StoreProof proof, JsonElement data)
    {
        var samples = Samples(data);
        var label = $"store proof '{proof.Name}'";
        if (samples is null)
        {
            return SmokeVerdict.Fail($"{label}: the store's answer is not an instant vector of numbers, so nothing is proven: {proof.Failure}");
        }

        if (samples.Count == 0)
        {
            return SmokeVerdict.Fail($"{label}: the query returned no series, so nothing is proven: {proof.Failure}");
        }

        var failing = samples.Where(sample => !proof.Expect.Holds(sample)).ToArray();
        return failing.Length == 0
            ? SmokeVerdict.Pass(string.Create(CultureInfo.InvariantCulture, $"{label}: {samples.Count} series, every value {proof.Expect.Text}"))
            : SmokeVerdict.Fail(string.Create(CultureInfo.InvariantCulture, $"{label}: {failing.Length} of {samples.Count} series do not satisfy {proof.Expect.Text} (first value {failing[0]}): {proof.Failure}"));
    }

    private static List<double>? Samples(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("resultType", out var type) || !data.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var rows = type.GetString() == "scalar" ? [result] : result.EnumerateArray().Select(static row => row.ValueKind == JsonValueKind.Object && row.TryGetProperty("value", out var value) ? value : default).ToArray();
        var samples = new List<double>();
        foreach (var pair in rows)
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2 || pair[1].ValueKind != JsonValueKind.String || !TryNumber(pair[1].GetString()!, out var number))
            {
                return null;
            }

            samples.Add(number);
        }

        return type.GetString() is "vector" or "scalar" ? samples : null;
    }

    private static bool TryNumber(string text, out double number)
    {
        (var known, number) = text switch
        {
            "+Inf" or "Inf" => (true, double.PositiveInfinity),
            "-Inf" => (true, double.NegativeInfinity),
            _ => (false, 0d),
        };
        return known || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }
}
