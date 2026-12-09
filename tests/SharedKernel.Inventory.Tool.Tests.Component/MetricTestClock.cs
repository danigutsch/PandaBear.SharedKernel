namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Supplies a deterministic operator clock for samples with independent source times.</summary>
internal sealed class MetricTestClock : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(100);
}
