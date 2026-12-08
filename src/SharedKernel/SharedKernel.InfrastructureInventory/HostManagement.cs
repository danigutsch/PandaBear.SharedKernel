namespace SharedKernel.InfrastructureInventory;

/// <summary>Identifies a host's trusted controller connection and its dedicated deployment workspace.</summary>
/// <param name="Ssh">The controller endpoint and credential references.</param>
/// <param name="Project">Stable Compose project identity used for ownership, observation and recovery.</param>
/// <param name="StagingRoot">Absolute guest directory for artifacts uploaded by the login account.</param>
/// <param name="StateRoot">Absolute guest directory reserved for root-owned deployment state.</param>
public sealed record HostManagement(ManagementSsh Ssh, string Project, string StagingRoot, string StateRoot);
