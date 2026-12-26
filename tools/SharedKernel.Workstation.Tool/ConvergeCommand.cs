using System.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation converge</c> command.</summary>
internal static class ConvergeCommand
{
    private const string Name = "converge";

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        var allowElevation = SudoStepCommand.AllowElevation();
        var distribution = HyperVFirewallCommand.Distribution(isRequired: false);
        return StepCommand.Create(
            new Command(Name, "Run every declared section that needs no decrypted document, in one fixed order. apply then checks all of them again."),
            workingDirectory,
            [allowElevation, distribution],
            async (request, cancellationToken) =>
            {
                WorkstationConverge converge = new(request.Configuration, request.Root, host)
                {
                    AllowElevation = request.ParseResult.GetValue(allowElevation),
                    Distribution = request.ParseResult.GetValue(distribution),
                };
                return await Write(await converge.Run(request.Apply, cancellationToken).ConfigureAwait(false), request).ConfigureAwait(false);
            },

            // WHY: The sections include those that start a declared program, or change the system in an elevated terminal.
            checksAccessOnWindows: true);
    }

    /// <summary>Prints the report and returns the highest exit code that a part of it reached.</summary>
    private static async Task<int> Write(WorkstationConvergeReport report, StepRequest request)
    {
        foreach (var step in report.Run.Steps)
        {
            await StepCommand.Write(step, request).ConfigureAwait(false);
        }

        foreach (var note in report.Notes)
        {
            await WorkstationCommandLine.WriteLines(request.Error, note).ConfigureAwait(false);
        }

        var undone = await WriteUndone(report.Verification, request).ConfigureAwait(false);
        foreach (var step in report.Run.Steps)
        {
            await WorkstationCommandLine.WriteLines(
                request.Output, $"{Name}: {step.Name}: {(undone.Contains(step.Name) ? "changed again" : Outcome(step))}").ConfigureAwait(false);
        }

        if (report.Run.Steps.Count == 0)
        {
            await WorkstationCommandLine.WriteLines(request.Output, $"{Name}: no section to run").ConfigureAwait(false);
        }

        if (report.CredentialFailure is { } failure)
        {
            await WorkstationCommandLine.WriteLines(request.Error, failure).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return report.Verification is { } verification
            ? Math.Max(StepCommand.ExitCode(report.Run), StepCommand.ExitCode(verification))
            : StepCommand.ExitCode(report.Run);
    }

    /// <summary>Prints what the check after an apply found, and returns the names of those sections.</summary>
    private static async Task<string[]> WriteUndone(ConvergenceReport? verification, StepRequest request)
    {
        StepReport[] undone = [.. (verification?.Steps ?? []).Where(static step => step.Observed.Kind != ObservationKind.Satisfied)];
        foreach (var step in undone)
        {
            await StepCommand.WriteRemaining(step.Name, step.Observed, request).ConfigureAwait(false);
            if (step.Observed.Reason is { } reason)
            {
                await WorkstationCommandLine.WriteLines(request.Error, $"{step.Name}: {reason}").ConfigureAwait(false);
            }
        }

        string[] names = [.. undone.Select(static step => step.Name)];
        if (names.Length > 0)
        {
            await WorkstationCommandLine.WriteLines(
                request.Error, $"{Name}: the check after the apply found differences in {string.Join(", ", names)}").ConfigureAwait(false);
        }

        return names;
    }

    private static string Outcome(StepReport step) => step switch
    {
        { Observed.Kind: ObservationKind.Satisfied } => "matches",
        { Observed.Kind: ObservationKind.Blocked } or { Remaining.Kind: ObservationKind.Blocked } => "blocked",
        { Executions.Count: 0 } => "differs",
        { Remaining.Kind: ObservationKind.Satisfied } => "applied",
        _ => StepCommand.IsRefused(step) ? "refused" : "failed",
    };
}
