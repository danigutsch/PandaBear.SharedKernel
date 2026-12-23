namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Settings of the conversions that every target shares, registered by <see cref="ConversionHostApplicationBuilderExtensions.AddConversions"/>
/// and checked when the host starts.
/// </summary>
public sealed class ConversionOptions
{
    /// <summary>The largest <see cref="QueueCapacity"/>.</summary>
    public const int MaximumQueueCapacity = 100_000;

    /// <summary>Gets the longest <see cref="ShutdownTimeout"/>.</summary>
    public static TimeSpan MaximumShutdownTimeout { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets how many events wait for each target at most, 1000 by default. An event that finds a target's queue full is dropped
    /// for that target and counted; it never waits. From 1 to <see cref="MaximumQueueCapacity"/>.
    /// </summary>
    public int QueueCapacity { get; set; } = 1000;

    /// <summary>
    /// Gets or sets how long stopping the host waits for the queued events to be sent, 5 seconds by default. What is not sent by then is
    /// dropped and counted. Greater than zero and at most <see cref="MaximumShutdownTimeout"/>.
    /// </summary>
    public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
