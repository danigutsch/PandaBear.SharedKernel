namespace SharedKernel.InfrastructureInventory;

/// <summary>Places an authenticated, single-node VictoriaLogs store on a site host.</summary>
/// <param name="Id">The resource identifier.</param>
/// <param name="Host">The selected site host.</param>
/// <param name="StorageRoot">The persistent logs directory.</param>
/// <param name="RetentionDays">The number of days to retain journal records.</param>
/// <param name="MaxDiskBytes">The storage limit in bytes.</param>
/// <param name="Username">The HTTP basic authentication username.</param>
/// <param name="Password">The reference used to supply the HTTP password.</param>
public sealed record VictoriaLogsService(string Id, string Host, string StorageRoot, int RetentionDays, long MaxDiskBytes, string Username, ServicePassword Password)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => [Password];

    /// <summary>Gets the optional host listener. Without a listener the service is available within the Compose network.</summary>
    public ServiceHttpEndpoint? Http { get; init; }

    /// <summary>Gets the systemd journal fields that identify a log stream.</summary>
    public IReadOnlyList<string> JournalStreamFields { get; init; } = [];
}
