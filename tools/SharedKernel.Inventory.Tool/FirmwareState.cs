namespace SharedKernel.Inventory.Tool;

/// <summary>What is known about the firmware of one device, from the one that needs action to the one that needs nothing said.</summary>
internal enum FirmwareState
{
    /// <summary>A newer version is known: the only state that is a call to action, so it is reported first.</summary>
    Behind,

    /// <summary>Nothing can say what the device runs. This is the failure the roster exists to make visible: a device with no reader disappears from a report that lists only what it can measure, and its absence then looks like health.</summary>
    Unknown,

    /// <summary>A version was read with nothing to compare it against. Knowing what runs is not knowing whether it is old.</summary>
    Unchecked,

    /// <summary>The reading is older than the declared window: the hardware has not changed, nobody has looked.</summary>
    Stale,

    /// <summary>A fresh reading matches the newest known version.</summary>
    Current,
}
