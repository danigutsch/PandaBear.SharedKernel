using System.CommandLine;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation remote</c> command.</summary>
internal static class RemoteCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("remote", "Send the committed profile of another machine to it through SSH, install its SDK and pinned tools, and compare its settings."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(!host.IsWindows, "Linux or macOS");
            var remote = await RemoteSteps.Create(request.Configuration, request.Root, host, cancellationToken).ConfigureAwait(false);
            var report = await new ConvergenceRun(remote.Steps).Run(request.Apply, cancellationToken: cancellationToken).ConfigureAwait(false);
            foreach (var step in report.Steps)
            {
                await StepCommand.Write(step, request).ConfigureAwait(false);
            }

            foreach (var note in remote.Notes)
            {
                await WorkstationCommandLine.WriteLines(request.Output, note).ConfigureAwait(false);
            }

            return StepCommand.ExitCode(report);
        });
}
