namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>
/// Tests that every outbox operation is the implementer's own, so no outbox inherits a default that throws.
/// </summary>
public sealed class IntegrationEventOutboxContractTests
{
    [Fact]
    public void Outbox_declares_every_enqueue_without_a_default_implementation()
    {
        // Act
        var defaulted = typeof(IIntegrationEventOutbox).GetMethods().Where(method => !method.IsAbstract).Select(method => method.Name);

        // Assert
        defaulted.ShouldBeEmpty();
    }
}
