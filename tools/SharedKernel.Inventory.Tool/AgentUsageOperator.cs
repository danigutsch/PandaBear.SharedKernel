using System.CommandLine;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads the token counters of the declared harnesses, one question each, and reports them in one shape. It only reads, and a store that cannot be read is unproven,
/// never a week without usage. Exit codes: 0 answered, 2 an invalid declaration or option, a refused query or a store that could not be read.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
internal sealed class AgentUsageOperator(Func<HttpMessageHandler>? openTransport = null)
{
    /// <summary>Prints the usage in the lookback window.</summary>
    /// <param name="io">Where the report goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="window">The lookback, such as <c>7d</c>.</param>
    /// <param name="seconds">The deadline of each request.</param>
    /// <param name="json">Whether to print JSON instead of the table.</param>
    /// <param name="ct">Cancels the run.</param>
    public async Task<int> Report(InvocationConfiguration io, string path, string window, double seconds, bool json, CancellationToken ct)
    {
        AgentUsageDeclaration site;
        try
        {
            site = await AgentUsageDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            return await Fail(io, InputFailure.Message("agent usage declaration", ex), ct).ConfigureAwait(false);
        }

        if (!DrillQueries.ValidWindow(window) || !SmokeOptions.Valid(seconds))
        {
            return await Fail(io, "REJECTED: give a window such as 7d and a finite positive timeout.", ct).ConfigureAwait(false);
        }

        var (header, refused) = MetricsLogin.SignIn(site.Login);
        if (refused is not null)
        {
            return await Fail(io, refused, ct).ConfigureAwait(false);
        }

        using var transport = (openTransport ?? OperatorHttp.Handler)();
        var (answers, failure) = await DrillStoreReader.Ask(transport, site.MetricsUrl, site.Harnesses.Select(harness => harness.Query(window)), window, TimeSpan.FromSeconds(seconds), ct, header).ConfigureAwait(false);
        if (failure is var (detail, unavailable))
        {
            return await Fail(io, $"{(unavailable ? "UNPROVEN" : "REJECTED")}: {site.Harnesses[answers.Count].Name} — {detail}", ct).ConfigureAwait(false);
        }

        try
        {
            var report = new AgentUsageReport(window, site.Harnesses, answers);
            if (json)
            {
                MetricQueryOutput.Json(io.Output, report.Json());
                return ToolExitCodes.Success;
            }

            foreach (var line in report.Lines())
            {
                await io.Output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
            }

            return ToolExitCodes.Success;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return await Fail(io, "UNPROVEN: the native result did not have the expected shape.", ct).ConfigureAwait(false);
        }
    }

    private static async Task<int> Fail(InvocationConfiguration io, string message, CancellationToken ct)
    {
        await io.Error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.NoResult;
    }
}
