using System.Text.Json;
using SharedKernel.InputNormalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads what a drill left in the metrics store and renders the record. Whatever comes back is data: alert names and label values are written by rule files and exporters, so they are escaped before they are printed.</summary>
internal static class DrillReport
{
    /// <summary>Renders the record.</summary>
    /// <param name="drill">The declaration.</param>
    /// <param name="window">The lookback.</param>
    /// <param name="fired">The instant result of the drilled alert's question.</param>
    /// <param name="anything">The instant result of the question about every alert.</param>
    /// <param name="notifications">The results for sent and failed notifications, or <see langword="null"/> when no integration is declared.</param>
    /// <exception cref="FormatException">A result does not have the shape of a native instant result.</exception>
    internal static IReadOnlyList<string> Render(DrillDeclaration drill, string window, JsonElement fired, JsonElement anything, (JsonElement Sent, JsonElement Failed)? notifications)
    {
        var reached = MetricQueryOutput.Vector(fired).GetArrayLength() > 0;
        var others = MetricQueryOutput.Vector(anything).EnumerateArray()
            .Select(row => (Name: Label(row, "alertname"), Severity: Label(row, "severity")))
            .Where(item => item.Name != ControlCharacters.Escape(drill.Alert))
            .Select(item => $"{item.Name}({item.Severity})").Order(StringComparer.Ordinal).ToArray();
        var lines = new List<string>
        {
            $"drill record, last {window}",
            $"  {drill.Alert} reached firing: " + (reached ? "YES" : "NO - the source was not down long enough, or the alert's own guard was not satisfied")
        };
        if (notifications is { } counted)
        {
            lines.Add($"  notifications ({drill.Integration}): {Single(counted.Sent)} sent, {Single(counted.Failed)} failed");
        }

        lines.Add(others.Length == 0
            ? "  ALSO firing in the window: nothing else"
            : "  ALSO firing in the window: " + string.Join(", ", others) + " - this is what WAS firing, not what the stop caused. Read it against the same window before the drill; a name that is new here is the noise the drill was run to find");
        if (!reached)
        {
            lines.Add("  VERDICT: nothing was proven. A quiet window is not a pass.");
        }

        return lines;
    }

    private static string Label(JsonElement row, string name)
        => ControlCharacters.Escape(row.GetProperty("metric").TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "?");

    private static string Single(JsonElement result)
        => MetricQueryOutput.Vector(result) is { } rows && rows.GetArrayLength() > 0 ? ControlCharacters.Escape(rows[0].GetProperty("value")[1].GetString() ?? "0") : "0";
}
