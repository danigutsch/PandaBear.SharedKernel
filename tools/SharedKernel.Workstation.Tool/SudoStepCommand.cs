using System.CommandLine;
using SharedKernel.Convergence;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>Builds the commands of the steps that read and change the host through <c>sudo</c>.</summary>
internal static class SudoStepCommand
{
    /// <summary>Creates a command with <c>plan</c> and <c>apply</c> below it, which use <c>sudo</c> only with <c>--allow-elevation</c>.</summary>
    /// <param name="command">The command without subcommands.</param>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    /// <param name="accountCanRead">Whether the account can read the state itself; otherwise a <c>plan</c> without <c>sudo</c> stops at the first read.</param>
    /// <param name="createStep">Creates the step from the request and the runner of its programs.</param>
    public static Command Create(
        Command command,
        string workingDirectory,
        WorkstationHost host,
        bool accountCanRead,
        Func<StepRequest, IProcessRunner, IConvergenceStep> createStep)
    {
        var name = command.Name;
        Option<bool> allowElevation = new("--allow-elevation") { Description = "Allow sudo. plan then runs sudo -n, which never asks for a password." };
        return StepCommand.Create(command, workingDirectory, [allowElevation], async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var mayElevate = request.ParseResult.GetValue(allowElevation);
            if (mayElevate)
            {
                SudoProcessRunner privileged = request.Apply ? new(host.Changer) : new(host.Observer) { NonInteractive = true };
                var step = createStep(request, privileged);
                return await RunElevated(step, request, privileged, host, cancellationToken).ConfigureAwait(false);
            }

            if (request.Apply)
            {
                throw new InvalidOperationException($"{name} changes the host as root. Add --allow-elevation to allow sudo.");
            }

            var reader = accountCanRead ? host.Observer : new ElevationRequiredRunner(name);
            return await StepCommand.Run(createStep(request, reader), request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        }, ReadTrusted);
    }

    /// <summary>
    /// Reads the configuration only when no other account can change it, because it decides what root does. A plan without <c>sudo</c> has the
    /// same rule, so it reports the problem before an apply.
    /// </summary>
    private static async Task<WorkstationConfiguration> ReadTrusted(string root, CancellationToken cancellationToken) => OperatingSystem.IsLinux()
        ? await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(root), cancellationToken).ConfigureAwait(false)
        : await WorkstationConfiguration.Read(root, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs the step and then makes <c>sudo</c> forget its credentials, because even <c>sudo -n</c> extends those that it still has.</summary>
    private static async Task<int> RunElevated(
        IConvergenceStep step, StepRequest request, SudoProcessRunner privileged, WorkstationHost host, CancellationToken cancellationToken)
    {
        string? failure;
        int exitCode;
        try
        {
            exitCode = await StepCommand.Run(step, request, mayElevate: request.Apply, cancellationToken).ConfigureAwait(false);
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
