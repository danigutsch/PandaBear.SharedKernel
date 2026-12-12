namespace SharedKernel.Testing.Messaging;

/// <summary>
/// One integration event recorded by <see cref="CapturingIntegrationEventOutbox" />.
/// </summary>
/// <param name="IntegrationEvent">
/// The enqueued integration event, typed as <see cref="object" /> because an interface with static abstract members cannot be
/// a type argument; assert its concrete type in the test.
/// </param>
/// <param name="WorkflowCorrelationId">The workflow correlation identifier, or <see langword="null" /> when none was given.</param>
public sealed record EnqueuedIntegrationEvent(object IntegrationEvent, Guid? WorkflowCorrelationId);
