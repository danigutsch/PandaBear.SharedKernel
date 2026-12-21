using System.Globalization;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the report of a roster: one row per device, the worst first, and one line that counts the states.</summary>
internal static class FirmwareReport
{
    /// <summary>Classifies every device, including the ones with no reader: dropping them is the failure mode, not a tidy report.</summary>
    /// <param name="roster">The roster.</param>
    /// <param name="today">The date that age is counted to.</param>
    /// <returns>The rows ordered by state, then device, then what, each ordinally.</returns>
    public static IReadOnlyList<FirmwareRow> Rows(FirmwareRoster roster, DateOnly today)
        => [.. roster.Devices.Select(device => new FirmwareRow(device, FirmwareClassifier.State(device, roster.StaleAfterDays, today)))
            .OrderBy(static row => row.State).ThenBy(static row => row.Device.Device, StringComparer.Ordinal).ThenBy(static row => row.Device.What, StringComparer.Ordinal)];

    /// <summary>Renders the rows and the summary line.</summary>
    /// <param name="rows">The rows.</param>
    public static string Text(IReadOnlyList<FirmwareRow> rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            var device = row.Device;
            var read = device.ReadOn is { } readOn ? $" read {readOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} by {device.ReadBy}" : string.Empty;
            text.Append(Mark(row.State)).Append(' ').Append(device.Device).Append(": ").Append(device.What).Append(" - ").Append(device.Version ?? "-")
                .Append(" [").Append(device.UpdatePath).Append(']').Append(read).Append('\n');

            // WHY: The reason belongs beside the row it explains: a device that cannot be read is only useful in a report if the report says why.
            if (row.State is FirmwareState.Unknown or FirmwareState.Unchecked && device.Why is not null)
            {
                text.Append("          ").Append(device.Why).Append('\n');
            }
        }

        var counts = Enum.GetValues<FirmwareState>().Select(state => (state, count: rows.Count(row => row.State == state))).Where(static pair => pair.count > 0)
            .Select(static pair => $"{Name(pair.state)}={pair.count.ToString(CultureInfo.InvariantCulture)}");
        return text.Append(rows.Count == 0 ? "no devices in the roster" : string.Join("  ", counts)).ToString();
    }

    private static string Name(FirmwareState state) => state switch
    {
        FirmwareState.Behind => "behind",
        FirmwareState.Unknown => "unknown",
        FirmwareState.Unchecked => "unchecked",
        FirmwareState.Stale => "stale",
        _ => "current",
    };

    private static string Mark(FirmwareState state) => state switch
    {
        FirmwareState.Behind => "BEHIND  ",
        FirmwareState.Unknown => "unknown ",
        FirmwareState.Unchecked => "unchecked",
        FirmwareState.Stale => "stale   ",
        _ => "ok      ",
    };
}
