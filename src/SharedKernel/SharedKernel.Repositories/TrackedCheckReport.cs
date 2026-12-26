using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>Writes the result line of each tracked-check lane and the counts and duration of the run.</summary>
/// <param name="output">Receives the report.</param>
internal sealed class TrackedCheckReport(TextWriter output)
{
    /// <summary>The exit code by which a lane says that its tool is unavailable.</summary>
    public const int ToolUnavailable = 77;

    private readonly Stopwatch _total = Stopwatch.StartNew();
    private long _laneStarted;
    private int _ran;
    private int _skipped;
    private bool _unchanged;
    private bool _failed;

    /// <summary>Reports a failure, such as a lane that failed before its command started.</summary>
    public async Task Fail(string failure, CancellationToken ct)
    {
        _failed = true;
        await output.WriteLineAsync($"FAIL: {failure}".AsMemory(), ct).ConfigureAwait(false);
    }

    /// <summary>Reports a lane that no changed file selects.</summary>
    public async Task SkipUnchanged(string name, CancellationToken ct)
    {
        _skipped++;
        _unchanged = true;
        await output.WriteLineAsync($"skip: {name} (no changed files)".AsMemory(), ct).ConfigureAwait(false);
    }

    /// <summary>Starts the clock of the lane that <see cref="Finish"/> reports.</summary>
    public void StartLane() => _laneStarted = Stopwatch.GetTimestamp();

    /// <summary>Reports a lane by the exit code of its command, where 77 means that its tool is unavailable.</summary>
    public async Task Finish(string name, int exitCode, bool strict, CancellationToken ct)
    {
        var elapsed = Stopwatch.GetElapsedTime(_laneStarted);
        switch (exitCode)
        {
            case ToolUnavailable when !strict:
                _skipped++;
                await output.WriteLineAsync($"skip: {name} (tool unavailable)".AsMemory(), ct).ConfigureAwait(false);
                break;
            case ToolUnavailable:
                await Fail($"{name} (tool unavailable)", ct).ConfigureAwait(false);
                break;
            case 0:
                _ran++;
                await output.WriteLineAsync($"ok: {name} ({Seconds(elapsed)})".AsMemory(), ct).ConfigureAwait(false);
                break;
            default:
                _ran++;
                await Fail($"{name} (exit {exitCode}, {Seconds(elapsed)})", ct).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>Writes the counts and the duration of the run, after a failure line when no lane ran or was skipped as unchanged.</summary>
    /// <returns>0 when no lane failed, otherwise 1.</returns>
    public async Task<int> Complete(CancellationToken ct)
    {
        if (_ran == 0 && !_failed && !_unchanged)
        {
            await Fail("no checks ran", ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync($"ran {_ran}, skipped {_skipped} in {Seconds(_total.Elapsed)}".AsMemory(), ct).ConfigureAwait(false);
        return _failed ? 1 : 0;
    }

    private static string Seconds(TimeSpan elapsed) => string.Create(CultureInfo.InvariantCulture, $"{elapsed.TotalSeconds:F1} s");
}
