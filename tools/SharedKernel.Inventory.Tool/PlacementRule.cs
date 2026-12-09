namespace SharedKernel.Inventory.Tool;

/// <summary>What a declared placement says about an app, which is the part of it that can be checked.</summary>
internal enum PlacementRule
{
    /// <summary>The placement names a reason to stay where it is, and nothing about the app contradicts it.</summary>
    Free,

    /// <summary>Only the app's data directory has to travel, so the app must bind no host path outside the data root.</summary>
    Travels,

    /// <summary>A bind outside the data root is the reason the app stays, so it must have one.</summary>
    Pinned,

    /// <summary>The service has moved: it is absent from the active apps, and the other places that assert its host agree.</summary>
    Moved
}
