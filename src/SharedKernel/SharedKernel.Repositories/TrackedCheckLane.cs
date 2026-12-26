using System.Text.Json;

namespace SharedKernel.Repositories;

/// <summary>One lane of a tracked-check configuration.</summary>
/// <param name="Name">The name in the report: the configured name, or the executable.</param>
/// <param name="Pathspec">The Git pathspec of the files that the command reads.</param>
/// <param name="Changes">The pathspecs of the other inputs of the lane.</param>
/// <param name="Command">The executable and its arguments.</param>
internal sealed record TrackedCheckLane(string Name, string Pathspec, IReadOnlyList<string> Changes, IReadOnlyList<string> Command)
{
    /// <summary>Reads the lanes of a configuration document.</summary>
    /// <exception cref="InvalidOperationException">The document has no lanes array or a lane is invalid.</exception>
    public static List<TrackedCheckLane> ReadAll(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("lanes", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The tracked-check configuration requires a lanes array.");
        }

        var lanes = new List<TrackedCheckLane>(array.GetArrayLength());
        foreach (var lane in array.EnumerateArray())
        {
            if (lane.ValueKind != JsonValueKind.Object
                || !lane.TryGetProperty("pathspec", out var pathspecValue) || pathspecValue.ValueKind != JsonValueKind.String
                || pathspecValue.GetString() is not { } pathspec || string.IsNullOrWhiteSpace(pathspec) || pathspec.Contains('\0', StringComparison.Ordinal)
                || !lane.TryGetProperty("command", out var elements) || elements.ValueKind != JsonValueKind.Array || elements.GetArrayLength() == 0)
            {
                throw new InvalidOperationException($"Lane {lanes.Count + 1} needs a Git pathspec and a nonempty command array.");
            }

            var command = new List<string>(elements.GetArrayLength());
            foreach (var element in elements.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } argument || argument.Contains('\0', StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Lane {lanes.Count + 1} command arguments must be strings without null characters.");
                }

                command.Add(argument);
            }

            if (string.IsNullOrWhiteSpace(command[0]))
            {
                throw new InvalidOperationException($"Lane {lanes.Count + 1} needs an executable name.");
            }

            lanes.Add(new TrackedCheckLane(ReadName(lane, lanes.Count + 1) ?? command[0], pathspec, TrackedCheckChanges.ReadPathspecs(lane, lanes.Count + 1), command));
        }

        return lanes;
    }

    /// <summary>Returns the optional name that the report uses for a lane instead of its executable.</summary>
    private static string? ReadName(JsonElement lane, int number)
    {
        if (!lane.TryGetProperty("name", out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && value.GetString() is { } name && !string.IsNullOrWhiteSpace(name)
            ? name
            : throw new InvalidOperationException($"Lane {number} name must be a nonempty string.");
    }
}
