using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs commands in the guest with a time limit. The guest decides how long its commands take and what they answer, so a command without an answer
/// must not hold a run, and what it answers is not trusted.
/// </summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestShell(GuestRun run)
{
    private const string Limiter = "/usr/bin/timeout";

    /// <summary>Runs a command in the guest.</summary>
    /// <param name="limit">How long it may take.</param>
    /// <param name="command">The absolute path of the program in the guest and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>How the command ended, or <see langword="null"/> when the guest gave no answer in time.</returns>
    /// <exception cref="InvalidOperationException">The host could not run the command, which is no answer of the guest.</exception>
    public async Task<ProcessOutput?> Ask(TimeSpan limit, string[] command, CancellationToken cancellationToken)
    {
        if (limit <= TimeSpan.Zero)
        {
            return null;
        }

        var target = run.Provider.InGuest(command);

        // WHY: The program runs as root, which this process may not be able to end, so a limiter that is root ends it. The token is only the second line.
        var seconds = Math.Max(limit.TotalSeconds, 0.001).ToString("0.###", CultureInfo.InvariantCulture);
        using CancellationTokenSource bound = new(limit * 2, run.Time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, bound.Token);
        ProcessOutput answer;
        try
        {
            answer = await run.Programs.Ask([Limiter, "--signal=TERM", "--kill-after=2", seconds, .. target], either.Token).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception) when (exception.Message.StartsWith("Failed to start ", StringComparison.Ordinal))
        {
            throw NotRun(UntrustedText.Shown(exception.Message));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (exception is AggregateException or TimeoutException)
        {
            // WHY: The runner reports a program of root that it cannot end as an AggregateException.
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        return answer.ExitCode switch
        {
            124 or 137 => null,
            125 => throw NotRun("timeout failed on this host with exit code 125, or the command in the guest returned that code"),
            126 => throw NotRun($"{target[0]} cannot be run on this host, or the command in the guest returned the exit code 126"),
            127 when Array.Find([Limiter, target[0]], program => !run.Programs.Exists(program)) is { } missing => throw NotRun($"this host has no {missing}"),
            _ => answer,
        };
    }

    private InvalidOperationException NotRun(string cause) =>
        new($"No command can be run in the guest {run.Declaration.Name}: {cause}. The recorded host key was not changed.");
}
