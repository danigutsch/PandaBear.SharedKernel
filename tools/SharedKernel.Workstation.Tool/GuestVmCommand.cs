using System.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation guest-vm</c> commands.</summary>
internal static class GuestVmCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "guest-vm";

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        var command = SudoStepCommand.CreateRun(
            new Command(Name, "Create and check the declared virtual machine, whose network leaves the host only through an allowlist proxy."),
            workingDirectory,
            host.Workstation,
            Run,
            changer: host.GuestChanger);
        command.Subcommands.Add(GuestTokenCommand.Create(workingDirectory, host));
        command.Subcommands.Add(GuestConnectCommand.Create(host));
        return command;
    }

    private static async Task<int> Run(WorkstationSteps steps, StepRequest request, bool mayElevate, CancellationToken cancellationToken)
    {
        var guest = GuestVmSteps.Create(steps);
        var report = await new ConvergenceRun(guest.Steps).Run(request.Apply, (_, _) => mayElevate, cancellationToken).ConfigureAwait(false);
        foreach (var step in report.Steps)
        {
            await StepCommand.Write(step, request).ConfigureAwait(false);
        }

        foreach (var note in guest.Notes)
        {
            await WorkstationCommandLine.WriteLines(request.Error, $"{Name}: note: {note}").ConfigureAwait(false);
        }

        return request.Apply ? ApplyExitCode(report) : StepCommand.ExitCode(report);
    }

    /// <summary>Returns the exit code of the first step that did not end as declared, because every later one is only held back by it.</summary>
    private static int ApplyExitCode(ConvergenceReport report)
    {
        if (report.IsComplete)
        {
            return ToolExitCodes.Success;
        }

        var first = report.Steps.First(static step => (step.Remaining ?? step.Observed).Kind != ObservationKind.Satisfied);
        return StepCommand.IsRefused(first) || (first.Remaining ?? first.Observed).Kind == ObservationKind.Blocked ? ToolExitCodes.NoResult : ToolExitCodes.Failed;
    }
}
