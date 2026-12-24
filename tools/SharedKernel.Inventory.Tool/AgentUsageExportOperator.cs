using System.CommandLine;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Adds the new lines of the usage ledger to the running totals and sends every total to the declared OTLP address as a cumulative sum.
/// The totals are saved before they are sent, so an endpoint that does not answer loses nothing: the next run sends the same or larger totals.
/// Exit codes: 0 exported or nothing to do, 2 an invalid declaration, a ledger line or totals file that cannot be trusted, or totals that were not accepted.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
/// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
internal sealed class AgentUsageExportOperator(Func<HttpMessageHandler>? openTransport = null, TimeProvider? time = null)
{
    private const int MaxLedgerBytes = 67_108_864;
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Runs one export and returns the process exit code.</summary>
    /// <param name="io">Where the report goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="seconds">The deadline of the request.</param>
    /// <param name="ct">Cancels the run.</param>
    public async Task<int> Run(InvocationConfiguration io, string path, double seconds, CancellationToken ct)
    {
        AgentUsageExportDeclaration site;
        try
        {
            site = await AgentUsageExportDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            return await Fail(io, InputFailure.Message("agent usage export declaration", ex), ct).ConfigureAwait(false);
        }

        if (!SmokeOptions.Valid(seconds))
        {
            return await Fail(io, "REJECTED: give a finite positive timeout.", ct).ConfigureAwait(false);
        }

        if (!File.Exists(site.LedgerFile) && !File.Exists(site.TotalsFile))
        {
            return await Skip(io, "no usage is recorded", ct).ConfigureAwait(false);
        }

        using var held = Lock(site.LockFile);
        return held is null
            ? await Skip(io, "another export is running", ct).ConfigureAwait(false)
            : await Export(io, site, TimeSpan.FromSeconds(seconds), ct).ConfigureAwait(false);
    }

    /// <summary>Opens the lock file for this process alone, or returns <see langword="null"/> when another process holds it.</summary>
    private static FileStream? Lock(string path)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private async Task<int> Export(InvocationConfiguration io, AgentUsageExportDeclaration site, TimeSpan deadline, CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds() * 1_000_000;
        AgentUsageTotals totals;
        try
        {
            totals = await AgentUsageTotals.Load(site.TotalsFile, now, ct).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return await Fail(io, "REJECTED: the totals file is not readable; nothing was exported.", ct).ConfigureAwait(false);
        }

        var before = totals.Lines;
        try
        {
            await Read(site.LedgerFile, totals, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or OverflowException)
        {
            return await Fail(io, $"REJECTED: ledger line {totals.Lines + 1} is not a usage record; nothing was exported.", ct).ConfigureAwait(false);
        }

        if (totals.Series.Count == 0)
        {
            return await Skip(io, "no usage is recorded", ct).ConfigureAwait(false);
        }

        try
        {
            totals.Save(site.TotalsFile, ct);
        }
        catch (IOException)
        {
            return await Fail(io, "REJECTED: the totals file cannot be written; nothing was exported.", ct).ConfigureAwait(false);
        }

        if (await Send(site.OtlpUrl, Request(totals, now), deadline, ct).ConfigureAwait(false) is { } failure)
        {
            return await Fail(io, $"UNPROVEN: the usage is recorded but was not exported ({failure}).", ct).ConfigureAwait(false);
        }

        var report = new JsonObject { ["exported"] = true, ["lines"] = totals.Lines - before, ["series"] = totals.Series.Count };
        await io.Output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    /// <summary>Adds every complete line after the consumed part of the ledger. A ledger shorter than that part was emptied and is read from its start.</summary>
    private static async Task Read(string path, AgentUsageTotals totals, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        await using (stream.ConfigureAwait(false))
        {
            if (stream.Length < totals.Offset)
            {
                totals.Offset = 0;
                totals.Lines = 0;
            }

            stream.Position = totals.Offset;
            var buffer = new byte[(int)Math.Min(stream.Length - totals.Offset, MaxLedgerBytes)];
            await stream.ReadExactlyAsync(buffer, ct).ConfigureAwait(false);
            var rest = buffer.AsMemory();
            for (var end = rest.Span.IndexOf((byte)'\n'); end >= 0; end = rest.Span.IndexOf((byte)'\n'))
            {
                totals.Add(AgentUsageLine.Parse(rest[..end]));
                totals.Offset += end + 1;
                totals.Lines++;
                rest = rest[(end + 1)..];
            }
        }
    }

    private static byte[] Request(AgentUsageTotals totals, long now)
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

    private async Task<string?> Send(Uri url, byte[] body, TimeSpan deadline, CancellationToken ct)
    {
        try
        {
            using var http = OperatorHttp.Client(openTransport ?? OperatorHttp.Handler);
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/x-protobuf") } } };
            return await OperatorHttp.Send(http, request, deadline, static _ => null, static (response, _) => response.IsSuccessStatusCode ? null : FormattableString.Invariant($"the endpoint answered HTTP {(int)response.StatusCode}"), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            return ex is OperationCanceledException ? "the endpoint did not answer in time" : "the endpoint could not be reached";
        }
    }

    private static async Task<int> Skip(InvocationConfiguration io, string reason, CancellationToken ct)
    {
        await io.Output.WriteLineAsync(new JsonObject { ["exported"] = false, ["reason"] = reason }.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private static async Task<int> Fail(InvocationConfiguration io, string message, CancellationToken ct)
    {
        await io.Error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.NoResult;
    }
}
