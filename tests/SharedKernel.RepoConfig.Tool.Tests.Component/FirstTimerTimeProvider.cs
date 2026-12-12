namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Runs on the system clock and signals when the first timer starts, such as the first delay of a wait that polls for a state
/// it has just found missing.
/// </summary>
internal sealed class FirstTimerTimeProvider : TimeProvider
{
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets a task that completes when the first timer is created.</summary>
    public Task FirstTimer => _started.Task;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        _started.TrySetResult();
        return base.CreateTimer(callback, state, dueTime, period);
    }
}
