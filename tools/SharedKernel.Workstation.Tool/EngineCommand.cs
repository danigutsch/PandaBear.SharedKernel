using System.CommandLine;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation engine</c> command.</summary>
internal static class EngineCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        var engine = StepCommand.Create(
            new Command("engine", "Connect Windows with the rootless Podman of a WSL distribution through TLS with a certificate on both sides. Run it at both ends."),
            workingDirectory,
            [],
            async (request, cancellationToken) => await StepCommand.Run(CreateStep(request, host), request, mayElevate: false, cancellationToken).ConfigureAwait(false));
        engine.Subcommands.Add(StepCommand.Create(
            new Command("identity", "Install the certificate and the private key of this end from the JSON document on standard input."),
            workingDirectory,
            [],
            async (request, cancellationToken) =>
            {
                var (declaration, role) = Read(request, host);
                var identity = await ProtectedInput.Read(host, json => EngineIdentity.ParseDocument(json, declaration, role), cancellationToken).ConfigureAwait(false);
                EngineIdentityStep step = new(identity, role == EngineRole.Client ? host.LocalData : WorkstationCommandLine.Home(host));
                return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
            }));
        return engine;
    }

    private static (EngineDeclaration Declaration, EngineRole Role) Read(StepRequest request, WorkstationHost host)
    {
        WorkstationCommandLine.RequirePlatform(host.IsLinux || host.IsWindows, "Linux or Windows");
        return (WorkstationCommandLine.Required(request.Configuration.Engine, "engine"), host.IsWindows ? EngineRole.Client : EngineRole.Server);
    }

    private static IConvergenceStep CreateStep(StepRequest request, WorkstationHost host)
    {
        var (declaration, role) = Read(request, host);
        return role == EngineRole.Client
            ? new EngineClientStep(declaration, host.LocalData, host.FindPodman(), host.EngineEnvironment, host.Observer)
            : new EngineServerStep(declaration, WorkstationCommandLine.Home(host), host.RuntimeDirectory, host.Observer);
    }
}
