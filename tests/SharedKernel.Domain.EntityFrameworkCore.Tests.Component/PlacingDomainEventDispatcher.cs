namespace SharedKernel.Domain.EntityFrameworkCore.Tests.Component;

/// <summary>
/// Records the dispatched events and places another order while it handles the first one.
/// </summary>
/// <param name="other">The order to place.</param>
internal sealed class PlacingDomainEventDispatcher(Order other) : IDomainEventDispatcher
{
    private readonly List<IDomainEvent> dispatched = [];

    /// <summary>
    /// Gets the dispatched events in order.
    /// </summary>
    public IReadOnlyList<IDomainEvent> Dispatched => dispatched;

    /// <inheritdoc />
    public async ValueTask Dispatch<TDomainEvent>(TDomainEvent domainEvent, CancellationToken ct)
        where TDomainEvent : IDomainEvent => await Dispatch((IDomainEvent)domainEvent, ct);

    /// <inheritdoc />
    public ValueTask Dispatch(IDomainEvent domainEvent, CancellationToken ct)
    {
        dispatched.Add(domainEvent);
        if (dispatched.Count == 1)
        {
            other.Place();
        }

        return ValueTask.CompletedTask;
    }
}
