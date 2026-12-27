using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Waits until the first start of the guest has ended, because cloud-init replaces the host keys during it. The guest is asked for its state and never
/// to wait, so it cannot hold the run longer than the declared time and one answer.
/// </summary>
/// <param name="run">What the steps share.</param>
/// <param name="shell">Runs the commands in the guest.</param>
internal sealed class GuestFirstBoot(GuestRun run, GuestShell shell)
{
    private const string Program = "/usr/bin/cloud-init";
    private const string Absent = "absent";
    private const string Failed = "error";

    private static readonly string[] States = ["not started", "running", "done", Failed, "disabled"];
    private static readonly string[] Ended = ["done", Failed, "disabled", Absent];

    private readonly DateTimeOffset _deadline = run.Time.GetUtcNow() + run.Patience.FirstBoot;

    /// <summary>Returns how long the next command may take.</summary>
    public TimeSpan Left()
    {
        var left = _deadline + run.Patience.Answer - run.Time.GetUtcNow();
        return left < run.Patience.Answer ? left : run.Patience.Answer;
    }

    /// <summary>Waits for the end.</summary>
    /// <exception cref="InvalidOperationException">The first start did not end in time.</exception>
    public async Task Wait(CancellationToken cancellationToken)
    {
        while (true)
        {
            var answer = await shell.Ask(Left(), [Program, "status"], cancellationToken).ConfigureAwait(false);
            var state = await State(answer, cancellationToken).ConfigureAwait(false);
            if (Ended.Contains(state, StringComparer.Ordinal))
            {
                Report(state!);
                return;
            }

            if (run.Time.GetUtcNow() >= _deadline)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The guest {run.Declaration.Name} did not finish its first start within {run.Patience.FirstBoot.TotalMinutes:0} minutes (last answer: {Describe(answer, state)}). Run the command again when it has started."));
            }

            await Task.Delay(run.Patience.Interval, run.Time, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string? Field(ProcessOutput? output, string name) =>
        output?.StandardOutput.Split('\n').FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal))?[name.Length..].Trim();

    /// <summary>Returns a state that cloud-init has. Another answer is no state, and is not repeated.</summary>
    private async Task<string?> State(ProcessOutput? answer, CancellationToken cancellationToken)
    {
        if (answer?.ExitCode == 127)
        {
            return Absent;
        }

        var state = Field(answer, "status: ");
        if (state != Failed)
        {
            return States.Contains(state, StringComparer.Ordinal) ? state : null;
        }

        // WHY: cloud-init reports an error as soon as it has one, so only the extended status says whether it still runs.
        var detail = await shell.Ask(Left(), [Program, "status", "--long"], cancellationToken).ConfigureAwait(false);
        return Field(detail, "extended_status: ") switch
        {
            "error - done" => Failed,
            { } extended when extended is "error - running" or "error - not started" or "error - disabled" => extended,
            null => "error, without the extended status that says whether it has ended",
            _ => "error, with an extended status that is not known",
        };
    }

    private string Describe(ProcessOutput? answer, string? state)
    {
        if (state is not null)
        {
            return "status: " + state;
        }

        if (answer is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"none within {run.Patience.Answer.TotalSeconds:0.#} seconds");
        }

        var error = UntrustedText.Shown(answer.StandardError);
        return $"exit code {answer.ExitCode}, {(error.Length == 0 ? "no state that cloud-init has" : error)}";
    }

    private void Report(string state)
    {
        if (state == Failed)
        {
            run.Note($"cloud-init reported an error in the guest {run.Declaration.Name}. Its first start has ended, so the host key is final. Run 'cloud-init status --long' in the guest to see the error.");
        }
        else if (state == Absent)
        {
            run.Note($"The image of the guest {run.Declaration.Name} has no cloud-init, so nothing replaces its host key during the first start.");
        }
    }
}
