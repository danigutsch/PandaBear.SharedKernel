using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>The local record of every lane: when it last ran, when it last worked and what it exited with. It is replaced whole, atomically and owner-only.</summary>
internal static class RecordRunState
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Reads the state file; a missing, oversized or malformed file counts as no state, as it did before.</summary>
    /// <param name="path">The state file.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<JsonObject> Load(string path, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(path, 4_194_304, ct).ConfigureAwait(false);
            return bytes is not null && JsonNode.Parse(bytes) is JsonObject { } root && root["lanes"] is JsonObject ? root : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Records one run and returns the lane's entry. The last success moves only when the run succeeded.</summary>
    /// <param name="state">The state to change.</param>
    /// <param name="lane">The lane.</param>
    /// <param name="exitCode">What the lane exited with.</param>
    /// <param name="seconds">When the run happened, in seconds since the Unix epoch.</param>
    internal static (double LastRun, double LastSuccess) Record(JsonObject state, string lane, int exitCode, double seconds)
    {
        var lanes = state["lanes"] as JsonObject ?? [];
        state["lanes"] = lanes;
        var previous = lanes[lane] is JsonObject { } entry && entry["last_success"] is JsonValue { } value && value.TryGetValue<double>(out var last) ? last : 0;
        var success = exitCode == 0 ? seconds : previous;
        lanes[lane] = new JsonObject { ["last_run"] = seconds, ["last_success"] = success, ["rc"] = exitCode };
        return (seconds, success);
    }

    /// <summary>Writes the state with its names in ordinal order, replacing the file atomically with owner-only permissions on Unix.</summary>
    /// <param name="path">The state file; its directory is created when it is missing.</param>
    /// <param name="state">The state.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="IOException">The directory or the file cannot be written.</exception>
    internal static void Save(string path, JsonObject state, CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        try
        {
            if (!Directory.Exists(directory) && !OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            else
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException("The state directory cannot be created.", ex);
        }

        SecureFile.WriteAllText(path, Sorted(state).ToJsonString(Indented), overwrite: true, ct);
    }

    /// <summary>Renders the three series of one lane in the text exposition format, each stamped with the run's time in milliseconds.</summary>
    /// <param name="prefix">The name every series starts with.</param>
    /// <param name="lane">The lane, which must already be valid.</param>
    /// <param name="exitCode">What the lane exited with.</param>
    /// <param name="entry">When it last ran and when it last worked, in seconds.</param>
    /// <param name="stamp">The sample timestamp in milliseconds.</param>
    internal static string Render(string prefix, string lane, int exitCode, (double LastRun, double LastSuccess) entry, long stamp)
        => string.Create(CultureInfo.InvariantCulture,
            $"{prefix}_last_run_timestamp_seconds{{lane=\"{lane}\"}} {entry.LastRun:R} {stamp}\n{prefix}_last_success_timestamp_seconds{{lane=\"{lane}\"}} {entry.LastSuccess:R} {stamp}\n{prefix}_exit_code{{lane=\"{lane}\"}} {exitCode} {stamp}\n");

    private static JsonNode Sorted(JsonNode node)
        => node is JsonObject map ? new JsonObject(map.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => KeyValuePair.Create(pair.Key, pair.Value is null ? null : Sorted(pair.Value)))) : node.DeepClone();
}
