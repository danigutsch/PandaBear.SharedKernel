namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler for StructNotification that completes immediately without side effects.
/// </summary>
internal sealed class StructNotificationHandler : INotificationHandler<StructNotification>
{
    /// <inheritdoc />
    public ValueTask Handle(StructNotification notification, CancellationToken ct)
    {
        return ValueTask.CompletedTask;
    }
}
