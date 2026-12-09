namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A clock that a test moves.</summary>
internal sealed class RecordRunClock : TimeProvider
{
    /// <summary>Gets or sets the moment the clock reports.</summary>
    internal DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_250);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
