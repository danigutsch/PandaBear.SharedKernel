namespace SharedKernel.Android.Tests.Unit;

/// <summary>A clock whose pauses between two reads of the phone are almost nothing. Longer limits stay as they are.</summary>
internal sealed class QuickPollTimeProvider : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(callback, state, dueTime == TimeSpan.FromSeconds(2) ? TimeSpan.FromMilliseconds(1) : dueTime, period);
}
