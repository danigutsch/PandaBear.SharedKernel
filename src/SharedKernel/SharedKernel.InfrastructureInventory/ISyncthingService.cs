namespace SharedKernel.InfrastructureInventory;

/// <summary>Identifies either source of a native peer's local device identity.</summary>
internal interface ISyncthingService
{
    /// <summary>Gets the identity that must belong to only one writer in the site.</summary>
    string DeviceId { get; }
}
