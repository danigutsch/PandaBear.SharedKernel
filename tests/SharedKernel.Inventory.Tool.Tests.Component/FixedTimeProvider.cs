namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A clock that never moves, so the days left on a generated certificate are exact.</summary>
/// <param name="now">The moment it reports.</param>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => now;
}
