namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A clock whose local time is a given moment, in a time zone without offset.</summary>
/// <param name="local">The local moment.</param>
internal sealed class FixedLocalClock(DateTime local) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(local, DateTimeKind.Utc));

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
