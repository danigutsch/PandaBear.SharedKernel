namespace SharedKernel.Inventory.Tool;

/// <summary>Decides the state of a device, in the order that the design requires.</summary>
internal static class FirmwareClassifier
{
    /// <summary>Classifies one device.</summary>
    /// <param name="device">The device.</param>
    /// <param name="staleAfterDays">How many days old a reading may be.</param>
    /// <param name="today">The date that age is counted to.</param>
    public static FirmwareState State(FirmwareDevice device, int staleAfterDays, DateOnly today)
    {
        if (device.Version is null || device.ReadOn is not { } readOn)
        {
            // WHY: Without any reading it is Unknown, not Unchecked: nothing here can say what it runs, which is a different and worse answer.
            return FirmwareState.Unknown;
        }

        if (device.LatestVersion is not null && !string.Equals(device.LatestVersion, device.Version, StringComparison.Ordinal))
        {
            return FirmwareState.Behind;
        }

        if (today.DayNumber - readOn.DayNumber > staleAfterDays)
        {
            return FirmwareState.Stale;
        }

        // WHY: Knowing what runs is not knowing whether it is old; reporting that as current would be the false claim being avoided.
        return device.LatestVersion is null ? FirmwareState.Unchecked : FirmwareState.Current;
    }
}
