using System.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>Builds the commands of the steps that read and change the host through <c>sudo</c>.</summary>
internal static class SudoStepCommand
{
    /// <summary>Creates the option that allows <c>sudo</c>.</summary>
    public static Option<bool> AllowElevation() =>
        new("--allow-elevation") { Description = "Allow sudo. plan then runs sudo -n, which never asks for a password." };

    /// <summary>Creates a command with <c>plan</c> and <c>apply</c> below it, which use <c>sudo</c> only with <c>--allow-elevation</c>.</summary>
    /// <param name="command">The command without subcommands.</param>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    /// <param name="createStep">Creates the step.</param>
    /// <param name="environment">Further variables of the elevated programs, never a secret.</param>
    public static Command Create(
        Command command,
        string workingDirectory,
        WorkstationHost host,
        Func<WorkstationSteps, IConvergenceStep> createStep,
        IReadOnlyDictionary<string, string>? environment = null) => CreateRun(
            command,
            workingDirectory,
            host,
            async (steps, request, mayElevate, cancellationToken) => await StepCommand.Run(createStep(steps), request, mayElevate, cancellationToken).ConfigureAwait(false),
            environment);

    /// <summary>Creates a command like <see cref="Create"/> that runs its steps itself.</summary>
    /// <param name="command">The command without subcommands.</param>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    /// <param name="run">Runs the steps, with whether an elevated change may run, and returns the exit code.</param>
    /// <param name="environment">Further variables of the elevated programs, never a secret.</param>
    /// <param name="changer">What runs the programs of an apply, or <see langword="null"/> for the runner of the host, which has no limits.</param>
    public static Command CreateRun(
        Command command,
        string workingDirectory,
        WorkstationHost host,
        Func<WorkstationSteps, StepRequest, bool, CancellationToken, Task<int>> run,
        IReadOnlyDictionary<string, string>? environment = null,
        IProcessRunner? changer = null)
    {
        var allowElevation = AllowElevation();
        return StepCommand.Create(command, workingDirectory, [allowElevation], async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            if (!request.ParseResult.GetValue(allowElevation))
            {
                if (request.Apply)
                {
                    throw new InvalidOperationException($"{command.Name} changes the host as root. Add --allow-elevation to allow sudo.");
                }

                return await run(request.Steps(host), request, false, cancellationToken).ConfigureAwait(false);
            }

            SudoProcessRunner sudo = new(request.Apply ? changer ?? host.Changer : host.Observer, environment ?? new Dictionary<string, string>())
            {
                NonInteractive = !request.Apply,
            };
            return await RunElevated(
                async () => await run(request.Steps(host, sudo), request, request.Apply, cancellationToken).ConfigureAwait(false), request, sudo, host).ConfigureAwait(false);
        });
    }

    /// <summary>Runs the steps and then makes <c>sudo</c> forget its credentials, because even <c>sudo -n</c> extends those that it still has.</summary>
    private static async Task<int> RunElevated(
        Func<Task<int>> run, StepRequest request, SudoProcessRunner privileged, WorkstationHost host)
    {
        string? failure;
        int exitCode;
        try
        {
            exitCode = await run().ConfigureAwait(false);
        }
        finally
        {
            // WHY: The canceled token of an interrupted run would leave the credentials in place.
            failure = await privileged.Forget(host.Observer, CancellationToken.None).ConfigureAwait(false);
            if (failure is not null)
            {
                await WorkstationCommandLine.WriteLines(
                    request.Error, $"{failure} The credentials of sudo can still be cached. Run sudo -k.").ConfigureAwait(false);
            }
        }

        return failure is null ? exitCode : ToolExitCodes.NoResult;
    }
}
