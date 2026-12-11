using System.Globalization;

namespace SharedKernel.DevContainers;

/// <summary>Lists and inspects the live containers of a private Podman engine for the cgroup budget's observation.</summary>
internal static class PodmanContainerMembers
{
    /// <summary>The failure reported when live container placement cannot be verified.</summary>
    internal const string ObservationFailure = "Could not verify live container placement for the private Podman engine.";

    private const string MemberFormat = "{{.ID}}\t{{.State.Running}}\t{{.State.Paused}}\t{{.State.Pid}}\t{{.State.ConmonPid}}\t{{.State.StartedAt}}";

    /// <summary>Lists the identifiers of the running and paused containers of the private engine.</summary>
    /// <exception cref="InvalidOperationException">The list failed or held an identifier that is not a full container ID.</exception>
    internal static async Task<string[]> Running(
        Func<string[], CancellationToken, Task<PodmanCommandResult>> query, CancellationToken ct)
    {
        var result = await query(["ps", "--quiet", "--no-trunc", "--filter", "status=running", "--filter", "status=paused"], ct)
            .ConfigureAwait(false);
        var ids = SplitLines(result.StandardOutput);
        return result.ExitCode == 0 && ids.All(static id => id.Length == 64 && id.All(char.IsAsciiHexDigitLower))
            ? ids : throw new InvalidOperationException(ObservationFailure);
    }

    /// <summary>
    /// Reads the payload and conmon process IDs and the start time of a live container, or <see langword="null"/> when the
    /// container stopped or was removed since it was listed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The inspection failed for a container that still runs, or its output was malformed.</exception>
    internal static async Task<(int Payload, int Conmon, string StartedAt)?> Inspect(
        string id, Func<string[], CancellationToken, Task<PodmanCommandResult>> query, CancellationToken ct)
    {
        var result = await query(["container", "inspect", "--format", MemberFormat, id], ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            // A container can be removed between the list and inspect calls.
            var remaining = await Running(query, ct).ConfigureAwait(false);
            return remaining.Contains(id, StringComparer.Ordinal) ? throw new InvalidOperationException(ObservationFailure) : null;
        }

        var fields = result.StandardOutput.TrimEnd('\r', '\n').Split('\t');
        if (fields is not [var actual, var running, var paused, var payload, var conmon, var startedAt]
            || !string.Equals(id, actual, StringComparison.Ordinal)
            || !bool.TryParse(running, out var isRunning) || !bool.TryParse(paused, out var isPaused)
            || string.IsNullOrWhiteSpace(startedAt))
        {
            throw new InvalidOperationException(ObservationFailure);
        }

        return isRunning || isPaused ? (ReadPid(payload), ReadPid(conmon), startedAt) : null;
    }

    private static int ReadPid(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 0 ? pid : 0;


    /// <summary>Splits command output into its non-empty lines.</summary>
    internal static string[] SplitLines(string text) => text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
}
