namespace SharedKernel.Android.Tests.Unit;

/// <summary>A clock whose limits pass at once, and that records them.</summary>
internal sealed class ImmediateTimeProvider : TimeProvider
{
    /// <summary>Gets the requested limits.</summary>
    public List<TimeSpan> Limits { get; } = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Limits.Add(dueTime);
        return base.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
    }
}
