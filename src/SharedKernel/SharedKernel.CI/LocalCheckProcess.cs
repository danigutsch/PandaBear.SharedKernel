using System.Diagnostics;
using System.Globalization;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.CI;

/// <summary>Runs the child processes of <see cref="LocalCheck"/> and turns how each one ends into the status of a lane.</summary>
/// <param name="run">Runs a child process after its start information is adjusted.</param>
/// <param name="limit">The longest time that one child may take.</param>
/// <param name="time">The clock that measures the limit.</param>
internal sealed class LocalCheckProcess(
    Func<string, string[], string, Action<ProcessStartInfo>, CancellationToken, Task<string>> run, TimeSpan limit, TimeProvider time)
{
    /// <summary>The most lines of a text that a report shows.</summary>
    public const int MaxLines = 20;

    private const int MaxLineLength = 300;

    /// <summary>
    /// Runs a child. A missing tool skips the lane, a refused socket and any other failure fail it, and the text of a failure is bounded
    /// and escaped.
    /// </summary>
    public async Task<(LaneStatus Status, string Text)> Attempt(string fileName, string[] arguments, string directory, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(limit, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            return (LaneStatus.Passed, await run(fileName, arguments, directory, ApplyEnvironment, linked.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            // WHY: The runner terminates the process tree before it reports the cancellation.
            return (LaneStatus.Failed, ControlCharacters.Escape(Path.GetFileName(fileName)) + " timed out after " + limit.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " seconds and its process tree was killed. Raise --timeout-minutes if it needs longer.");
        }
        catch (InvalidOperationException exception) when (!ct.IsCancellationRequested)
        {
            return exception is ProcessStartException
                ? (LaneStatus.Skipped, ControlCharacters.Escape(Path.GetFileName(fileName)) + " could not start, so it is not installed or not in an absolute PATH directory.")
                : (LaneStatus.Failed, Describe(exception.Message));
        }
    }

    /// <summary>Returns the reason of a failure from the output of a child.</summary>
    public static string Describe(string text)
    {
        if (SocketRefusal.IsRefused(text))
        {
            return SocketRefusal.Message;
        }

        var hint = text.StartsWith("Command failed (8)", StringComparison.Ordinal) ? "no test ran (exit code 8), so nothing was checked. " : string.Empty;
        return hint + Bound(text);
    }

    /// <summary>Keeps the last lines of untrusted process output, shortens each, and escapes what could drive a terminal.</summary>
    public static string Bound(string text)
    {
        var lines = text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var kept = lines.TakeLast(MaxLines).Select(static line => ControlCharacters.Escape(line.Length > MaxLineLength ? line[..MaxLineLength] + "..." : line));
        return string.Join(" | ", kept);
    }

    private static void ApplyEnvironment(ProcessStartInfo startInfo)
    {
        // WHY: A test host is not dotnet, but its tests can start builds too, and a build server needs a socket.
        ProcessEnvironment.DisableMSBuildServers(startInfo);
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    }
}
