using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation lan-route</c> command.</summary>
internal static class LanRouteCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => SudoStepCommand.CreateRun(
        new Command("lan-route", "Reach the local network on its own link while an overlay network has a route for the same prefix. Keeps every other routing rule."),
        workingDirectory,
        host,
        static async (steps, request, mayElevate, cancellationToken) =>
        {
            var step = steps.LanRoute();
            var exitCode = await StepCommand.Run(step, request, mayElevate, cancellationToken).ConfigureAwait(false);
            await StepCommand.WriteNotes(step.Name, step.Notes, request).ConfigureAwait(false);
            return exitCode;
        });
}
