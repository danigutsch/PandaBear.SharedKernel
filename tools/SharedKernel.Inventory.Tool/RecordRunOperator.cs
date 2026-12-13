using System.CommandLine;
using System.Text.Json.Nodes;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Records what an apply lane did: the local state file first, then three pushed series. It runs after the apply it describes, so a store that cannot be
/// reached never fails it: the state file is written, a note names the reason and the exit code stays 0. Only a declaration, a lane or an exit code that cannot be trusted,
/// or a state file that cannot be written, ends in 1, and the caller's own exit code is never touched by this tool.
/// </summary>
/// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the direct non-redirecting one.</param>
/// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
/// <param name="deadline">How long the store has to answer, or <see langword="null"/> for thirty seconds.</param>
internal sealed class RecordRunOperator(Func<HttpMessageHandler>? openTransport = null, TimeProvider? time = null, TimeSpan? deadline = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Records one run and returns the process exit code.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="lane">The lane, or <see langword="null"/> to derive it from <paramref name="command"/>.</param>
    /// <param name="command">The ansible command that was run.</param>
    /// <param name="exitCode">What the lane exited with.</param>
    /// <param name="push">Whether to push; without it only the state file is written.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Run(InvocationConfiguration io, string path, string? lane, IReadOnlyList<string> command, int exitCode, bool push, CancellationToken ct)
    {
        RecordRunDeclaration site;
        try
        {
            site = await RecordRunDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid apply-record declaration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if ((lane is null) == (command.Count == 0))
        {
            await io.Error.WriteLineAsync("Give either --lane or the command that was run after --.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        lane ??= RecordRunLane.Of(command);
        if (lane is null)
        {
            await io.Output.WriteLineAsync(new JsonObject { ["recorded"] = false, ["reason"] = "the command is not an apply" }.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        if (!RecordRunLane.Valid(lane) || exitCode is < 0 or > 255)
        {
            await io.Error.WriteLineAsync("The lane must be 1 to 64 letters, digits, '-', '_' or '.' and the exit code 0 to 255; nothing was recorded.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await Record(io, site, lane, exitCode, push, ct).ConfigureAwait(false);
    }

    private async Task<int> Record(InvocationConfiguration io, RecordRunDeclaration site, string lane, int exitCode, bool push, CancellationToken ct)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var state = await RecordRunState.Load(site.StateFile, ct).ConfigureAwait(false);
        var entry = RecordRunState.Record(state, lane, exitCode, now / 1000.0);
        try
        {
            RecordRunState.Save(site.StateFile, state, ct);
        }
        catch (IOException)
        {
            await io.Error.WriteLineAsync("The state file cannot be written; nothing was recorded or pushed.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var outcome = "skipped";
        if (push)
        {
            var failure = await RecordRunPush.Send(openTransport ?? OperatorHttp.Handler, site.PushUrl, RecordRunState.Render(site.Prefix, lane, exitCode, entry, now), deadline ?? TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            outcome = failure is null ? "pushed" : "failed";
            if (failure is not null)
            {
                await io.Error.WriteLineAsync($"NOTE: {lane} ran, but its record could not be pushed ({failure}); it is in the state file.".AsMemory(), ct).ConfigureAwait(false);
            }
        }

        var report = new JsonObject { ["recorded"] = true, ["lane"] = lane, ["exit_code"] = exitCode, ["push"] = outcome };
        await io.Output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
