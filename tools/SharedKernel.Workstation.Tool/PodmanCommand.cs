using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation podman</c> command.</summary>
internal static class PodmanCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        RootOption root = new(workingDirectory);
        Option<bool> force = new("--force") { Description = "Remove the resources. Without it the command only says what it would prune." };
        Command prune = new("prune", "Remove unused resources of the local rootless Podman that are older than the declared age.") { root, force };
        prune.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var configuration = await WorkstationCommandLine.Configuration(root, parseResult, cancellationToken).ConfigureAwait(false);
            var declaration = WorkstationCommandLine.Required(configuration.PodmanPrune, "podmanPrune");
            var remove = parseResult.GetValue(force);
            var report = await new PodmanPrune(declaration, remove ? host.Changer : host.Observer).Run(remove, output, cancellationToken).ConfigureAwait(false);
            if (report.Outcome == PodmanPruneOutcome.Previewed)
            {
                await output.WriteLineAsync(string.Create(
                    CultureInfo.InvariantCulture,
                    $"podman: would prune unused resources older than {declaration.OlderThanHours} hours: {string.Join(", ", declaration.Resources)}. Add --force to remove them.")
                    .AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            if (report.Detail is { } detail)
            {
                await WorkstationCommandLine.WriteLines(error, $"podman: {detail}").ConfigureAwait(false);
            }

            return report.Outcome switch
            {
                PodmanPruneOutcome.Refused => ToolExitCodes.NoResult,
                PodmanPruneOutcome.Failed => ToolExitCodes.Failed,
                _ => ToolExitCodes.Success,
            };
        }).ConfigureAwait(false));
        return new Command("podman", "Clean the local rootless Podman, or create its virtual machine.") { prune, Machine(workingDirectory, host) };
    }

    private static Command Machine(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("machine", "Create and start the default virtual machine of Podman when your account has none."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            var declaration = WorkstationCommandLine.Required(request.Configuration.PodmanMachine, "podmanMachine");
            WorkstationCommandLine.RequireAccount(host);
            PodmanMachineStep step = new(declaration, request.Apply ? host.Changer : host.Observer);
            return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        });
}
