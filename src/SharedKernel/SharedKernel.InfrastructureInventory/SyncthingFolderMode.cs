namespace SharedKernel.InfrastructureInventory;

/// <summary>Defines which changes a native folder may advertise or accept.</summary>
public enum SyncthingFolderMode
{
    /// <summary>Local and remote changes propagate in both directions.</summary>
    SendReceive,

    /// <summary>Advertise local changes without applying remote changes.</summary>
    SendOnly,

    /// <summary>Accept remote changes without advertising local changes.</summary>
    ReceiveOnly,
}
