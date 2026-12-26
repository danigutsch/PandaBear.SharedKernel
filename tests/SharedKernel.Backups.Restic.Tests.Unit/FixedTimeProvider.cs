namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A clock that always reports one instant.</summary>
/// <param name="now">The instant to report.</param>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => now;
}
