namespace SharedKernel.Inventory.Tool;

/// <summary>One piece of firmware that the site runs: which device owns it, how it is updated and what is known about it.</summary>
internal sealed class FirmwareDevice
{
    /// <summary>Gets the name of the device as it is known everywhere else.</summary>
    public required string Device { get; init; }

    /// <summary>Gets the physical thing whose firmware this is. A device can own several, and each updates by its own path.</summary>
    public required string What { get; init; }

    /// <summary>Gets how the firmware is updated: <c>automatic</c>, <c>lane</c> or <c>human</c>.</summary>
    public required string UpdatePath { get; init; }

    /// <summary>Gets the version that was read, or <see langword="null"/> when nothing was.</summary>
    public string? Version { get; init; }

    /// <summary>Gets the date that the version was read.</summary>
    public DateOnly? ReadOn { get; init; }

    /// <summary>Gets who read the version: <c>lane</c> or <c>human</c>.</summary>
    public string? ReadBy { get; init; }

    /// <summary>Gets the newest version that the vendor publishes, or <see langword="null"/> when nobody has looked.</summary>
    public string? LatestVersion { get; init; }

    /// <summary>Gets the reason that nothing can read the version, or that it was never read.</summary>
    public string? Why { get; init; }
}
