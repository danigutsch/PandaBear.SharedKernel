namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler for ClassNotification annotated with notification order 5, used to check handler ordering.
/// </summary>
[NotificationOrder(5)]
internal sealed class OrderedClassNotificationHandler : INotificationHandler<ClassNotification>
{
    /// <inheritdoc />
    public ValueTask Handle(ClassNotification notification, CancellationToken ct)
    {
        return ValueTask.CompletedTask;
    }
}
