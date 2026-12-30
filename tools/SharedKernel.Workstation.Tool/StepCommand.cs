using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>Builds the <c>plan</c> and <c>apply</c> commands of a convergence step and runs the step.</summary>
internal static class StepCommand
{
    /// <summary>Creates a command with <c>plan</c> and <c>apply</c> below it, which read the configuration first.</summary>
    /// <param name="command">The command without subcommands.</param>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="options">The options of both subcommands besides <c>--root</c>.</param>
    /// <param name="run">Runs the step and returns the exit code.</param>
    /// <param name="maySkipAccessCheck">
    /// Whether the command takes <see cref="WorkstationCommandLine.SkipAccessCheckName"/>. Only a command that starts no declared program and
    /// never runs elevated may.
    /// </param>
    public static Command Create(
        Command command,
        string workingDirectory,
        Option[] options,
        Func<StepRequest, CancellationToken, Task<int>> run,
        bool maySkipAccessCheck = false)
    {
        Option<bool> skip = new(WorkstationCommandLine.SkipAccessCheckName) { Description = WorkstationCommandLine.SkipAccessCheckDescription };
        return CreateModes(command, workingDirectory, maySkipAccessCheck ? [.. options, skip] : options, async (mode, cancellationToken) =>
        {
            // WHY: The step takes its files from the path that the configuration was read from, also when a link to it changes meanwhile.
            var resolved = mode with { Root = FilePaths.ResolveLinks(mode.Root) };
            var skipsAccessCheck = maySkipAccessCheck && mode.ParseResult.GetValue(skip);
            var configuration = await WorkstationCommandLine.Configuration(resolved.Root, skipsAccessCheck, cancellationToken).ConfigureAwait(false);
            return await run(new StepRequest(configuration, resolved), cancellationToken).ConfigureAwait(false);
        });
    }

    /// <summary>Creates a command with <c>plan</c> and <c>apply</c> below it, whose work reads the configuration itself.</summary>
    /// <param name="command">The command without subcommands.</param>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="options">The options of both subcommands besides <c>--root</c>.</param>
    /// <param name="run">Does the work and returns the exit code.</param>
    public static Command CreateModes(
        Command command, string workingDirectory, Option[] options, Func<ModeRequest, CancellationToken, Task<int>> run)
    {
        command.Subcommands.Add(Mode("plan", "Report what differs. Changes nothing.", apply: false));
        command.Subcommands.Add(Mode("apply", "Change what differs, and check the result.", apply: true));
        return command;

        Command Mode(string name, string description, bool apply)
        {
            RootOption root = new(workingDirectory);
            Command mode = new(name, description) { root };
            foreach (var option in options)
            {
                mode.Options.Add(option);
            }

            mode.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
                await run(new ModeRequest(root.GetExistingDirectory(parseResult), parseResult, apply, output, error), cancellationToken).ConfigureAwait(false))
                .ConfigureAwait(false));
            return mode;
        }
    }

    /// <summary>Runs a step and prints its changes to the output, and what blocks or fails to the error output.</summary>
    /// <param name="step">The step.</param>
    /// <param name="request">The request.</param>
    /// <param name="mayElevate">Whether an elevated change may run.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>
    /// <see cref="ToolExitCodes.Success"/> when the host matches, <see cref="ToolExitCodes.Failed"/> when it does not, and
    /// <see cref="ToolExitCodes.NoResult"/> when the step is blocked or a change was not allowed.
    /// </returns>
    public static async Task<int> Run(IConvergenceStep step, ModeRequest request, bool mayElevate, CancellationToken cancellationToken)
    {
        var report = await new ConvergenceRun([step]).Run(request.Apply, (_, _) => mayElevate, cancellationToken).ConfigureAwait(false);
        await Write(report.Steps[0], request).ConfigureAwait(false);
        return ExitCode(report);
    }

    /// <summary>Returns the exit code of a run: the highest one that a step of it reached.</summary>
    /// <param name="report">The report of the run.</param>
    public static int ExitCode(ConvergenceReport report)
    {
        var isRefused = report.IsBlocked || report.Steps.Any(IsRefused);
        return isRefused ? ToolExitCodes.NoResult : report.IsComplete ? ToolExitCodes.Success : ToolExitCodes.Failed;
    }

    /// <summary>Reports whether a change of the step was not allowed.</summary>
    /// <param name="result">The report of the step.</param>
    public static bool IsRefused(StepReport result) =>
        result.Executions.Any(static execution => execution.Outcome is ChangeOutcome.ElevationDenied or ChangeOutcome.Unsupported);

    /// <summary>Prints the changes of a step to the output, and what blocks or fails to the error output.</summary>
    /// <param name="result">The report of the step.</param>
    /// <param name="request">The request.</param>
    public static async Task Write(StepReport result, ModeRequest request)
    {
        var observed = result.Observed;
        if (request.Apply)
        {
            await WriteExecutions(result, request).ConfigureAwait(false);
        }
        else
        {
            foreach (var change in observed.PlannedChanges)
            {
                await WorkstationCommandLine.WriteLines(request.Output, $"{result.Name}: would {change.Description}").ConfigureAwait(false);
            }
        }

        var reason = observed.Reason ?? result.Remaining?.Reason;
        if (reason is not null)
        {
            await WorkstationCommandLine.WriteLines(request.Error, $"{result.Name}: {reason}").ConfigureAwait(false);
        }

        if (observed.Kind == ObservationKind.Satisfied)
        {
            await WorkstationCommandLine.WriteLines(request.Output, $"{result.Name}: nothing to change").ConfigureAwait(false);
        }
    }

    /// <summary>Prints what a step found that the user should know and that needs no change.</summary>
    /// <param name="name">The name of the step.</param>
    /// <param name="notes">The notes.</param>
    /// <param name="request">The request.</param>
    public static async Task WriteNotes(string name, IReadOnlyList<string> notes, ModeRequest request)
    {
        foreach (var note in notes)
        {
            await WorkstationCommandLine.WriteLines(request.Error, $"{name}: note: {note}").ConfigureAwait(false);
        }
    }

    /// <summary>Prints the changes that an observation after an apply still plans.</summary>
    /// <param name="name">The name of the step.</param>
    /// <param name="observed">The observation, or <see langword="null"/>.</param>
    /// <param name="request">The request.</param>
    public static async Task WriteRemaining(string name, StepObservation? observed, ModeRequest request)
    {
        foreach (var change in observed?.PlannedChanges ?? [])
        {
            await WorkstationCommandLine.WriteLines(request.Error, $"{name}: still needs to {change.Description}").ConfigureAwait(false);
        }
    }

    private static async Task WriteExecutions(StepReport result, ModeRequest request)
    {
        foreach (var execution in result.Executions)
        {
            if (execution.Outcome == ChangeOutcome.Applied)
            {
                await WorkstationCommandLine.WriteLines(request.Output, $"{result.Name}: {execution.Description}").ConfigureAwait(false);
            }
            else
            {
                await WorkstationCommandLine.WriteLines(
                    request.Error, $"{result.Name}: could not {execution.Description}: {ControlCharacters.Escape(execution.Detail ?? "no reason was given")}").ConfigureAwait(false);
            }
        }

        await WriteRemaining(result.Name, result.Remaining, request).ConfigureAwait(false);
    }
}
