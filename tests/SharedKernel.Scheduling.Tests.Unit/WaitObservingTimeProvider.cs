using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.Scheduling.Tests.Unit;

/// <summary>
/// A fake time provider that reports each timer it creates. A polling service creates one timer each time it starts waiting for
/// its next poll and none when a wake is already pending, so a reported timer means the service is idle.
/// </summary>
internal sealed class WaitObservingTimeProvider : FakeTimeProvider
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);
    private readonly Channel<TimeSpan> waits = Channel.CreateUnbounded<TimeSpan>();

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        waits.Writer.TryWrite(dueTime);

        return timer;
    }

    /// <summary>Waits until the next timer is created and returns its due time.</summary>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The due time of the timer.</returns>
    public async Task<TimeSpan> NextWait(CancellationToken ct) => await waits.Reader.ReadAsync(ct).AsTask().WaitAsync(WaitBound, ct);
}
