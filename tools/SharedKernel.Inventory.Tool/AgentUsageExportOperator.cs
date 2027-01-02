using System.CommandLine;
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
            await AgentUsageLedger.Read(site.LedgerFile, totals, ct).ConfigureAwait(false);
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

        var (header, refused) = MetricsLogin.SignIn(site.Login);
        if (refused is not null)
        {
            return await Fail(io, refused, ct).ConfigureAwait(false);
        }

        if (await AgentUsageOtlp.Send(openTransport, site.OtlpUrl, header, AgentUsageOtlp.Request(totals, now), deadline, ct).ConfigureAwait(false) is { } failure)
        {
            return await Fail(io, $"UNPROVEN: the usage is recorded but was not exported ({failure}).", ct).ConfigureAwait(false);
        }

        var report = new JsonObject { ["exported"] = true, ["lines"] = totals.Lines - before, ["series"] = totals.Series.Count };
        await io.Output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.Success;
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
