using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation engine</c> commands.</summary>
internal static class EngineCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => new("engine", "A rootless Podman that other hosts reach through SSH.")
    {
        StepCommand.Create(
            new Command("server", "Offer the Podman of this account at its private socket, and turn off the forbidden units."),
            workingDirectory,
            [],
            async (request, cancellationToken) => await StepCommand.Run(Server(request, host), request, mayElevate: false, cancellationToken).ConfigureAwait(false)),
        StepCommand.Create(
            new Command("client", "Keep the declared Podman connection of this account."),
            workingDirectory,
            [],
            async (request, cancellationToken) => await StepCommand.Run(Client(request, host), request, mayElevate: false, cancellationToken).ConfigureAwait(false)),
    };

    private static EngineServerStep Server(StepRequest request, WorkstationHost host)
    {
        WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
        return new EngineServerStep(WorkstationCommandLine.Required(request.Configuration.Engine?.Server, "engine.server"), host.RuntimeDirectory, host.Observer);
    }

    private static EngineClientStep Client(StepRequest request, WorkstationHost host) => new(
        WorkstationCommandLine.Required(request.Configuration.Engine?.Client, "engine.client"), WorkstationCommandLine.Home(host), host.FindPodman(), host.Observer)
    {
        SystemRoot = host.SystemRoot,
    };
}
