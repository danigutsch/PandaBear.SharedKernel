namespace SharedKernel.InfrastructureInventory;

/// <summary>A folder shared with the selected devices in its declared direction.</summary>
/// <param name="Id">The logical folder ID used by every member.</param>
/// <param name="Directory">A dedicated directory name under the persistent files root.</param>
/// <param name="Devices">Remote device IDs allowed to synchronize this folder.</param>
public sealed record SyncthingFolder(string Id, string Directory, IReadOnlyList<string> Devices)
{
    /// <summary>Gets the folder's synchronization direction.</summary>
    public SyncthingFolderMode Mode { get; init; }

    /// <summary>Gets the native XML and control API spelling for the selected mode.</summary>
    /// <exception cref="InvalidOperationException">The folder has an unsupported mode.</exception>
    public string NativeMode => Mode switch
    {
        SyncthingFolderMode.SendReceive => "sendreceive",
        SyncthingFolderMode.SendOnly => "sendonly",
        SyncthingFolderMode.ReceiveOnly => "receiveonly",
        _ => throw new InvalidOperationException("The selected synchronization direction is unsupported."),
    };
}
