namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Reference-type notification annotated to dispatch its handlers in parallel.
/// </summary>
[NotificationDispatch(NotificationDispatchStrategy.Parallel)]
internal sealed record ParallelClassNotification : INotification;
