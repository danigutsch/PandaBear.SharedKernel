namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>A clock whose timestamp moves only when a test advances it.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private long _ticks;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    /// <summary>Moves the clock forward.</summary>
    /// <param name="time">How far to move it.</param>
    internal void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);
}
