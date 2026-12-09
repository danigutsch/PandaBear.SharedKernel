namespace SharedKernel.Inventory.Tool;

/// <summary>Where an attempt to turn impersonation on ended.</summary>
internal enum OpenCloudSwitchResult
{
    /// <summary>Every step ran, so impersonation is on.</summary>
    Ready,

    /// <summary>The first step failed, so nothing can have changed and nothing needs to be undone.</summary>
    Untouched,

    /// <summary>A later step failed after an earlier one stored the new value, so the switch must be put back.</summary>
    Landed,
}
