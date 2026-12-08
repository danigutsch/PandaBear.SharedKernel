namespace SharedKernel.InfrastructureInventory;

/// <summary>A rootless Forgejo server using a declared PostgreSQL service.</summary>
/// <param name="Id">Unique service identifier.</param>
/// <param name="Host">Site host identifier.</param>
/// <param name="StorageRoot">Parent directory for repository data and instance configuration.</param>
/// <param name="Database">Identifier of the PostgreSQL service.</param>
/// <param name="HttpNetwork">Network supplying the HTTP listen address on the target host.</param>
/// <param name="HttpPort">HTTP port to expose on the host.</param>
public sealed record ForgejoService(string Id, string Host, string StorageRoot, string Database, string HttpNetwork, int HttpPort)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <summary>Gets the optional archive custody and independent API readback policy.</summary>
    public ForgejoBackupPolicy? Backup { get; init; }

    /// <summary>Gets the optional public HTTP or HTTPS base URL advertised to clients.</summary>
    public Uri? ExternalUrl { get; init; }

    /// <summary>Gets the optional Git-over-SSH listener and advertised clone address.</summary>
    public ServiceSshEndpoint? Ssh { get; init; }
}
