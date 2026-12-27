namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler for ClassNotification that completes immediately without side effects.
/// </summary>
internal sealed class ClassNotificationHandler : INotificationHandler<ClassNotification>
{
    /// <inheritdoc />
    public ValueTask Handle(ClassNotification notification, CancellationToken ct)
    {
        return ValueTask.CompletedTask;
    }
}
