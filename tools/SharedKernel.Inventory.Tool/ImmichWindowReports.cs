using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the export reports of a window and keeps the newest record of every exported file.</summary>
internal static class ImmichWindowReports
{
    private const int MaxReportBytes = 67_108_864;

    /// <summary>Reads the reports in name order, which is run-time order, so that a later record of a file supersedes an earlier failure of it.</summary>
    /// <exception cref="InvalidDataException">A report is oversized, is not a list of objects or holds a record without a file.</exception>
    /// <exception cref="IOException">A report cannot be read.</exception>
    internal static async Task<Dictionary<string, JsonObject>> Latest(IEnumerable<string> reports, ImmichWindowFormat format, CancellationToken ct)
    {
        var rows = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var report in reports.OrderBy(static path => Path.GetFileName(path), StringComparer.Ordinal))
        {
            var bytes = await BoundedReader.ReadFile(report, MaxReportBytes, ct).ConfigureAwait(false) ?? throw new InvalidDataException("A report is larger than 64 MiB.");
            foreach (var record in JsonNode.Parse(bytes) as JsonArray ?? throw new InvalidDataException("A report is not a list of records."))
            {
                var row = record as JsonObject ?? throw new InvalidDataException("A report holds a record that is not an object.");
                rows[row[format.FileField] is JsonValue file && file.TryGetValue<string>(out var name) && name.Length > 0 ? name : throw new InvalidDataException("A report record has no file.")] = row;
            }
        }

        return rows;
    }

    /// <summary>Returns whether the member is present and neither null, false, zero nor empty, which is how an exporter marks an error or a flag.</summary>
    internal static bool Marked(JsonObject row, string member)
        => row[member] switch
        {
            null => false,
            JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
            JsonValue value when value.TryGetValue<string>(out var text) => text.Length > 0,
            JsonValue value when value.TryGetValue<long>(out var number) => number != 0,
            JsonArray array => array.Count > 0,
            JsonObject nested => nested.Count > 0,
            _ => true
        };

    /// <summary>Returns the text of the first marked member, or <see langword="null"/> when none is marked.</summary>
    internal static string? Failure(JsonObject row, IEnumerable<string> members)
        => members.FirstOrDefault(member => Marked(row, member)) is { } found ? (row[found] is JsonValue value && value.TryGetValue<string>(out var text) ? text : found) : null;
}
