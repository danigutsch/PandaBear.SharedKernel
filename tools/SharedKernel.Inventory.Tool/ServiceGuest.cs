using System.Diagnostics;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Provides bounded, pinned guest observation and byte-stream operations.</summary>
internal sealed class ServiceGuest(IProcessRunner observer, Func<ProcessStartInfo, byte[], CancellationToken, Task<Result>> send)
{
    /// <summary>Guest tools restricted to the observations selected by the planner.</summary>
    internal IProcessRunner Observer { get; } = observer;

    /// <summary>Connects both guest boundaries to the same pinned SSH session.</summary>
    internal static ServiceGuest Connect(ManagedHost host)
    {
        var transport = new BoundedProcessRunner(TimeSpan.FromMinutes(12));
        return new ServiceGuest(host.Administrative, async (command, input, token) =>
        {
            var target = host.Ssh.CreateCommand(AdministrativeRunner.Elevate(command));
            var result = await transport.Capture(target, input, 2048, 8192, token).ConfigureAwait(false);
            return result.ExitCode == 0 ? Result.Ok() : Result.Error("The native service operation failed its preconditions, authentication or readiness check.");
        });
    }

    /// <summary>Determines the native layout expected for each declared service.</summary>
    internal static string[] Layout(IEnumerable<InventoryService> services)
    {
        var declarations = services.ToArray();
        var replicas = ServiceMember.Replicas(declarations);
        var layout = new List<string>();
        foreach (var service in declarations.Where(service => service is not AuthentikService { StandbySystemIdentifier: not null }))
        {
            layout.AddRange([service.Id, replicas.TryGetValue(service.Id, out var system) ? "standby:" + system : Kind(service),
                service.StorageRoot, service is PostgresService db ? db.DatabaseName : "-"]);
            if (service is PaperlessService archive)
            {
                layout.AddRange([archive.Id + ".library", "paperless-library:" + archive.Library.MarkerSha256, archive.Library.Root, "-"]);
            }
        }

        return [.. layout];
    }

    private static string Kind(InventoryService service) => service switch
    {
        PostgresService => "postgres",
        ForgejoService => "forgejo",
        AuthentikService => "authentik",
        VictoriaMetricsService => "victoria-metrics",
        VictoriaLogsService => "victoria-logs",
        RestServerService => "rest-server",
        SyncthingService => "syncthing",
        PaperlessService => "paperless",
        _ => throw new ArgumentException("The selected service has no native storage layout.", nameof(service)),
    };

    /// <summary>Runs a read-only guest process and returns only its selected public output.</summary>
    internal static async Task<Result<string>> Read(IProcessRunner observer, string command, string[] arguments, CancellationToken token)
    {
        var result = await observer.Run(HostCommandLine.Command(command, arguments), null, token).ConfigureAwait(false);
        return result.ExitCode == 0 ? Result.Ok(result.StandardOutput.TrimEnd('\r', '\n')) : Result.Error<string>("A guest observation failed or the deployment ownership check refused access.");
    }

    /// <summary>Runs a native privileged command with sensitive standard input and suppresses both output streams.</summary>
    internal async Task<Result> Send(ProcessStartInfo command, byte[] input, CancellationToken token) => await send(command, input, token).ConfigureAwait(false);

    /// <summary>Builds a shell invocation with fixed source and positional inputs.</summary>
    internal static ProcessStartInfo Script(string source, params ReadOnlySpan<string> arguments) =>
        HostCommandLine.Command("/bin/sh", ["-eu", "-c", source, "service-operation", .. arguments]);
}
