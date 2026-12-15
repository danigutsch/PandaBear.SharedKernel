namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>A serializer that DI creates from its type and that always returns <c>typed</c>.</summary>
internal sealed class TypeRegisteredSerializer : IIntegrationEventSerializer
{
    /// <inheritdoc />
    public string Serialize<TIntegrationEvent>(TIntegrationEvent integrationEvent)
        where TIntegrationEvent : IIntegrationEvent => "typed";
}
