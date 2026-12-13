using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Everything the deployment pipeline must know about one kind of service: its processes, storage, sockets, readiness and credential checks. The planner, the observation and the
/// transaction ask this type instead of naming a kind. Only the rules between services, a writable database and a standby pair, are theirs.
/// </summary>
/// <param name="id">The declared service identifier, which also names the main process.</param>
/// <param name="storageRoot">The declared persistent directory.</param>
/// <param name="externalNetworks">The existing container networks that each process joins beside the project's own.</param>
internal abstract class DeployedService(string id, string storageRoot, IReadOnlyList<string> externalNetworks)
{
    /// <summary>Gets the declared service identifier.</summary>
    internal string Id => id;

    /// <summary>Gets the declared persistent directory.</summary>
    internal string StorageRoot => storageRoot;

    /// <summary>Gets the existing container networks that each process joins beside the project's own.</summary>
    internal IReadOnlyList<string> ExternalNetworks => externalNetworks;

    /// <summary>Gets the name that the guest scripts use for the storage format.</summary>
    internal abstract string StorageKind { get; }

    /// <summary>Gets the name of the database in the service's own storage, or a dash when it is not a database.</summary>
    internal virtual string DatabaseName => "-";

    /// <summary>Gets the rows that describe storage outside <see cref="StorageRoot"/> to the guest scripts.</summary>
    internal virtual IReadOnlyList<string> ExternalStorage => [];

    /// <summary>Gets the native Compose service names that must run.</summary>
    internal virtual IReadOnlyList<string> Processes => [id];

    /// <summary>Gets the process whose image runs a database, or <see langword="null"/>.</summary>
    internal virtual string? DatabaseProcess => null;

    /// <summary>Gets the health that Docker must report, which is empty for an image without a health check.</summary>
    internal virtual string Health => "healthy";

    /// <summary>Gets the user that the container must be configured with, or <see langword="null"/> when the image decides.</summary>
    internal virtual string? User => null;

    /// <summary>Gets a value indicating whether a process that runs but is not ready is recreated, because its settings are applied at start only.</summary>
    internal virtual bool RecreatesWhenUnready => false;

    /// <summary>Gets a value indicating whether a converged service still has its credentials verified on every explicit apply.</summary>
    internal virtual bool HasProtectedRead => false;

    /// <summary>Describes the only mounts and sockets that a process may have.</summary>
    /// <param name="process">One of <see cref="Processes"/>.</param>
    /// <param name="layout">Receives the expectations.</param>
    internal abstract void Describe(string process, ServiceLayout layout);

    /// <summary>Reads a process through its native application endpoint.</summary>
    /// <param name="observer">The guest's read-only tools.</param>
    /// <param name="host">The host.</param>
    /// <param name="process">One of <see cref="Processes"/>.</param>
    /// <param name="container">The observed container.</param>
    /// <param name="token">Cancels the reads.</param>
    /// <returns>The change that makes it ready, or <see langword="null"/> when it is.</returns>
    internal virtual Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token) => Task.FromResult<string?>(null);

    /// <summary>Waits until a service that was just applied has finished its own setup.</summary>
    internal virtual Task<Result> Commission(IProcessRunner observer, InventoryHost host, TimeProvider time, CancellationToken token) => Task.FromResult(Result.Ok());

    /// <summary>Requires the credentials that persistent state was initialized with to equal the approved ones, before anything is changed.</summary>
    internal virtual Task<Result> CheckInitialized(ServiceGuest guest, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => Task.FromResult(Result.Ok());

    /// <summary>Requires the approved credentials to pass a protected read of the running service.</summary>
    internal virtual Task<Result> VerifyCredentials(ServiceGuest guest, InventoryHost host, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => Task.FromResult(Result.Ok());

    /// <summary>Selects the services that run now. An identity service that waits as a physical standby runs only its database until an explicit role switch.</summary>
    internal static IEnumerable<DeployedService> Active(IEnumerable<InventoryService> declarations)
        => declarations.Where(static service => service is not AuthentikService { StandbySystemIdentifier: not null }).Select(static service => From(service));

    /// <summary>Returns the physical replica identity pinned by each standby application, by the database it waits on.</summary>
    internal static Dictionary<string, string> Replicas(IEnumerable<InventoryService> declarations) =>
        declarations.OfType<AuthentikService>().Where(identity => identity.StandbySystemIdentifier is not null)
            .ToDictionary(identity => identity.Database, identity => identity.StandbySystemIdentifier!, StringComparer.Ordinal);

    /// <summary>Selects how one declared service is deployed.</summary>
    /// <exception cref="ArgumentException">The service is not deployed through this pipeline.</exception>
    internal static DeployedService From(InventoryService service) => service switch
    {
        PostgresService database => new DeployedPostgres(database),
        ForgejoService forge => new DeployedForgejo(forge),
        AuthentikService identity => new DeployedAuthentik(identity),
        PaperlessService archive => new DeployedPaperless(archive),
        SyncthingService sync => new DeployedSyncthing(sync),
        RestServerService rest => new DeployedRestServer(rest),
        VictoriaMetricsService metrics => new DeployedVictoriaMetrics(metrics),
        VictoriaLogsService logs => new DeployedVictoriaLogs(logs),
        _ => throw new ArgumentException("The selected service has no native deployment.", nameof(service))
    };
}
