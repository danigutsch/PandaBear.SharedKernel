using System.CommandLine;
using System.Globalization;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reports what firmware every device in a declared roster runs, and which ones nobody is watching. It is read-only and asks no device: the versions are written into the roster
/// by whoever read them. Exit codes: 0 the report was written, 1 an invalid roster or date, or, with <c>--fail-on-behind</c>, a device that is known to be behind.
/// </summary>
/// <param name="time">The clock that supplies today, or <see langword="null"/> for the system clock.</param>
internal sealed class FirmwareOperator(TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Writes the report.</summary>
    /// <param name="io">Where the report goes.</param>
    /// <param name="site">The roster file.</param>
    /// <param name="today">The date that age is counted to as <c>yyyy-MM-dd</c>, or <see langword="null"/> for the date of the clock.</param>
    /// <param name="failOnBehind">Whether a device that is known to be behind makes the exit code 1.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Status(InvocationConfiguration io, string site, string? today, bool failOnBehind, CancellationToken ct)
    {
        DateOnly date;
        if (today is null)
        {
            date = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        }
        else if (!DateOnly.TryParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            await io.Error.WriteLineAsync("--today is a date written yyyy-MM-dd.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        FirmwareRoster roster;
        try
        {
            roster = await FirmwareRoster.Read(site, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid firmware roster: " + ex.Message : "Invalid firmware roster.").AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var rows = FirmwareReport.Rows(roster, date);
        await io.Output.WriteLineAsync(FirmwareReport.Text(rows).AsMemory(), ct).ConfigureAwait(false);
        return failOnBehind && rows.Any(static row => row.State == FirmwareState.Behind) ? 1 : 0;
    }
}
