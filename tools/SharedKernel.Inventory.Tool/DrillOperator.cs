using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans an alert drill and reads what it left in the metrics store. <c>plan</c> only does arithmetic on a declared window. <c>report</c> only reads: its questions
/// are fixed in <see cref="DrillQueries"/>, and a store that cannot be read is unproven, never a quiet drill. Exit codes: 0 done, 1 refused or invalid, 2 the store could not be read.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
/// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
internal sealed class DrillOperator(Func<HttpMessageHandler>? openTransport = null, TimeProvider? time = null)
{
    private static readonly string[] AtFormats = ["yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"];

    /// <summary>Prints the plan for a stop at <paramref name="at"/> or now.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="at">A local moment such as <c>2026-09-01T12:00</c>, or <see langword="null"/> for now.</param>
    /// <param name="refuse">Whether a stop that cannot finish inside the window is exit code 1.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Plan(InvocationConfiguration io, string path, string? at, bool refuse, CancellationToken ct)
    {
        var drill = await Declaration(io, path, ct).ConfigureAwait(false);
        if (drill is null)
        {
            return 1;
        }

        if (!DateTime.TryParseExact(at, AtFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment) && at is not null)
        {
            await io.Error.WriteLineAsync("--at is a local time such as 2026-09-01T12:00.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var plan = DrillPlan.Build(at is null ? (time ?? TimeProvider.System).GetLocalNow().DateTime : moment, drill);
        foreach (var line in DrillPlanText.Render(plan, drill))
        {
            await io.Output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }

        if (!refuse || plan.Allowed)
        {
            return 0;
        }

        await io.Error.WriteLineAsync($"REFUSED: {plan.Reason}".AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }

    /// <summary>Prints what fired in the lookback window.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="window">The lookback, such as <c>12h</c>.</param>
    /// <param name="seconds">The deadline of each request.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Report(InvocationConfiguration io, string path, string window, double seconds, CancellationToken ct)
    {
        var drill = await Declaration(io, path, ct).ConfigureAwait(false);
        if (drill is null)
        {
            return 1;
        }

        if (drill.MetricsUrl is null || !DrillQueries.ValidWindow(window) || !SmokeOptions.Valid(seconds))
        {
            await io.Error.WriteLineAsync("REJECTED: declare metricsUrl, give a window such as 12h, and a finite positive timeout.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var queries = DrillQueries.For(drill, window);
        using var transport = (openTransport ?? MetricCommandLine.OpenHandler)();
        var (answers, failure) = await DrillStoreReader.Ask(transport, drill.MetricsUrl, new[] { queries.Fired, queries.Anything, queries.Sent, queries.Failed }.OfType<string>(), window, TimeSpan.FromSeconds(seconds), ct).ConfigureAwait(false);
        if (failure is var (detail, unavailable))
        {
            await io.Error.WriteLineAsync(((unavailable ? "UNPROVEN: " : "REJECTED: ") + detail).AsMemory(), ct).ConfigureAwait(false);
            return unavailable ? 2 : 1;
        }

        return await Print(io, drill, window, answers, ct).ConfigureAwait(false);
    }

    private static async Task<int> Print(InvocationConfiguration io, DrillDeclaration drill, string window, List<JsonElement> answers, CancellationToken ct)
    {
        try
        {
            var lines = DrillReport.Render(drill, window, answers[0], answers[1], answers.Count > 2 ? (answers[2], answers[3]) : null);
            await io.Output.WriteLineAsync(string.Join('\n', lines).AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            await io.Error.WriteLineAsync("UNPROVEN: the native result did not have the expected shape.".AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }
    }

    private static async Task<DrillDeclaration?> Declaration(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await DrillDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid drill declaration: " + ex.Message : "Invalid drill declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
