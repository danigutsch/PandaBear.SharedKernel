using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>
/// Tests generated integration event contract registration, serialization and publishing to scoped handlers.
/// </summary>
public sealed class GeneratedIntegrationEventDispatchTests
{
    [Fact]
    public void Contract_registration_rejects_an_event_type_that_disagrees_with_the_contract()
    {
        // Arrange
        var register = GeneratedIntegrationEventTestServices.CreateContractRegistration(
            "wrong.event.type");

        // Act
        var exception = register.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("eventType");
        exception.Message.ShouldContain(TestIntegrationEvent.EventType, StringComparison.Ordinal);
        exception.Message.ShouldContain("wrong.event.type", StringComparison.Ordinal);
    }

    [Fact]
    public void Contract_registration_allows_the_same_JSON_metadata_instance_twice()
    {
        // Arrange
        var scenario = new IntegrationEventContractRegistrationScenario();
        JsonTypeInfo<TestIntegrationEvent> jsonTypeInfo = TestIntegrationEventJsonContext.Default.TestIntegrationEvent;
        scenario.Register(jsonTypeInfo);

        // Act
        scenario.Register(jsonTypeInfo);

        // Assert
        scenario.UnkeyedRegistrationCount.ShouldBe(1);
    }

    [Fact]
    public void Contract_registration_rejects_different_JSON_metadata_for_the_same_contract()
    {
        // Arrange
        var scenario = new IntegrationEventContractRegistrationScenario();
        var firstContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        var secondContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        JsonTypeInfo<TestIntegrationEvent> firstJsonTypeInfo = firstContext.TestIntegrationEvent;
        JsonTypeInfo<TestIntegrationEvent> secondJsonTypeInfo = secondContext.TestIntegrationEvent;
        scenario.Register(firstJsonTypeInfo);

        // Act
        Action register = () => scenario.Register(secondJsonTypeInfo);
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        var contractTypeName = typeof(TestIntegrationEvent).FullName.ShouldNotBeNull();
        exception.Message.ShouldContain(contractTypeName, StringComparison.Ordinal);
    }

    [Fact]
    public void Contract_registration_rejects_ambiguous_existing_JSON_metadata()
    {
        // Arrange
        var scenario = new IntegrationEventContractRegistrationScenario();
        var firstContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        var secondContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        JsonTypeInfo<TestIntegrationEvent> firstJsonTypeInfo = firstContext.TestIntegrationEvent;
        JsonTypeInfo<TestIntegrationEvent> secondJsonTypeInfo = secondContext.TestIntegrationEvent;
        scenario.AddExisting(firstJsonTypeInfo);
        scenario.AddExisting(secondJsonTypeInfo);

        // Act
        Action register = () => scenario.Register(firstJsonTypeInfo);
        var exception = register.ShouldThrow<InvalidOperationException>();

        // Assert
        var contractTypeName = typeof(TestIntegrationEvent).FullName.ShouldNotBeNull();
        exception.Message.ShouldContain(contractTypeName, StringComparison.Ordinal);
    }

    [Fact]
    public void Contract_registration_ignores_keyed_JSON_metadata()
    {
        // Arrange
        var scenario = new IntegrationEventContractRegistrationScenario();
        var keyedContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        var contractContext = new TestIntegrationEventJsonContext(new JsonSerializerOptions());
        JsonTypeInfo<TestIntegrationEvent> keyedJsonTypeInfo = keyedContext.TestIntegrationEvent;
        JsonTypeInfo<TestIntegrationEvent> contractJsonTypeInfo = contractContext.TestIntegrationEvent;
        scenario.RegisterKeyed("alternate", keyedJsonTypeInfo);

        // Act
        scenario.Register(contractJsonTypeInfo);

        // Assert
        scenario.GetUnkeyedMetadata().ShouldBeSameAs(contractJsonTypeInfo);
    }

    [Fact]
    public void Serialize_uses_registered_JSON_metadata()
    {
        // Arrange
        var serializer = GeneratedIntegrationEventTestServices.CreateSerializer();
        var eventId = Guid.CreateVersion7();
        var occurredAt = DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture);
        var integrationEvent = new TestIntegrationEvent(eventId, occurredAt, "Rio de Janeiro");

        // Act
        var json = serializer.Serialize(integrationEvent);

        // Assert
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        root.GetProperty(nameof(TestIntegrationEvent.EventId)).GetGuid().ShouldBe(eventId);
        root.GetProperty(nameof(TestIntegrationEvent.OccurredAt)).GetDateTimeOffset().ShouldBe(occurredAt);
        root.GetProperty(nameof(TestIntegrationEvent.Name)).GetString().ShouldBe("Rio de Janeiro");
    }

    [Fact]
    public async Task Publish_resolves_one_scoped_handler_and_forwards_the_deserialized_event_and_cancellation()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var publisher = delivery.Publisher;
        var eventId = Guid.CreateVersion7();
        var occurredAt = DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture);
        var integrationEvent = new TestIntegrationEvent(eventId, occurredAt, "Rio de Janeiro");
        var serializer = host.Serializer;
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, serializer.Serialize(integrationEvent));
        using var cancellationTokenSource = new CancellationTokenSource();
        host.Handlers.ShouldBeEmpty();

        // Act
        await publisher.Publish(envelope, cancellationTokenSource.Token);

        // Assert
        var handler = host.Handlers.ShouldHaveSingleItem();
        var deliveredEvent = handler.IntegrationEvent.ShouldNotBeNull();
        deliveredEvent.EventId.ShouldBe(eventId);
        deliveredEvent.OccurredAt.ShouldBe(occurredAt);
        deliveredEvent.Name.ShouldBe("Rio de Janeiro");
        handler.CancellationToken.ShouldBe(cancellationTokenSource.Token);
        handler.InvocationCount.ShouldBe(1);
    }

    [Fact]
    public async Task Publish_awaits_async_only_handler_disposal_without_post_success_failure()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var integrationEvent = new TestIntegrationEvent(
            Guid.CreateVersion7(),
            DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture),
            "Rio de Janeiro");
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, host.Serializer.Serialize(integrationEvent));

        // Act
        await delivery.Publisher.Publish(envelope, CancellationToken.None);

        // Assert
        var handler = host.Handlers.ShouldHaveSingleItem();
        handler.InvocationCount.ShouldBe(1);
        handler.IsDisposedAsynchronously.ShouldBeTrue();
        handler.DisposeAsyncCount.ShouldBe(1);
    }

    [Fact]
    public async Task Publish_delivers_two_registered_event_types_through_separate_scoped_handlers()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var occurredAt = DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture);
        var created = new TestIntegrationEvent(Guid.CreateVersion7(), occurredAt, "Rio de Janeiro");
        var updated = new TestUpdatedIntegrationEvent(Guid.CreateVersion7(), occurredAt, "Rio Atualizado");
        var createdEnvelope = TestEventEnvelopeFactory.Create(created, host.Serializer.Serialize(created));
        var updatedEnvelope = TestEventEnvelopeFactory.Create(updated, host.Serializer.Serialize(updated));

        // Act
        await delivery.Publisher.Publish(createdEnvelope, CancellationToken.None);
        await delivery.Publisher.Publish(updatedEnvelope, CancellationToken.None);

        // Assert
        host.Handlers.ShouldHaveCount(2);
        var createdHandler = host.Handlers[0];
        var updatedHandler = host.Handlers[1];
        createdHandler.IntegrationEvent.ShouldNotBeNull().ShouldBe(created);
        createdHandler.InvocationCount.ShouldBe(1);
        updatedHandler.UpdatedIntegrationEvent.ShouldNotBeNull().ShouldBe(updated);
        updatedHandler.InvocationCount.ShouldBe(1);
        ReferenceEquals(createdHandler, updatedHandler).ShouldBeFalse();
        createdHandler.IsDisposedAsynchronously.ShouldBeTrue();
        updatedHandler.IsDisposedAsynchronously.ShouldBeTrue();
    }

    [Fact]
    public async Task Publish_rejects_malformed_payload_before_invoking_the_handler()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var integrationEvent = new TestIntegrationEvent(
            Guid.CreateVersion7(),
            DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture),
            "Rio de Janeiro");
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, "{");

        // Act
        Func<Task> publish = async () => await delivery.Publisher.Publish(envelope, CancellationToken.None);
        _ = await publish.ShouldThrow<JsonException>();

        // Assert
        host.Handlers.ShouldBeEmpty();
    }

    [Fact]
    public async Task Publish_rejects_precancelled_delivery_before_invoking_the_handler()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var integrationEvent = new TestIntegrationEvent(
            Guid.CreateVersion7(),
            DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture),
            "Rio de Janeiro");
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, host.Serializer.Serialize(integrationEvent));
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        // Act
        Func<Task> publish = async () => await delivery.Publisher.Publish(envelope, cancellationTokenSource.Token);
        _ = await publish.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        host.Handlers.ShouldBeEmpty();
    }

    [Fact]
    public async Task Each_publish_creates_and_asynchronously_disposes_a_closed_typed_handler_scope()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var integrationEvent = new TestIntegrationEvent(
            Guid.CreateVersion7(),
            DateTimeOffset.Parse("2026-07-05T12:30:00+00:00", CultureInfo.InvariantCulture),
            "Rio de Janeiro");
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, host.Serializer.Serialize(integrationEvent));

        // Act
        await delivery.Publisher.Publish(envelope, CancellationToken.None);
        await delivery.Publisher.Publish(envelope, CancellationToken.None);

        // Assert
        host.Handlers.ShouldHaveCount(2);
        ReferenceEquals(host.Handlers[0], host.Handlers[1]).ShouldBeFalse();
        foreach (var handler in host.Handlers)
        {
            handler.IsDisposedAsynchronously.ShouldBeTrue();
            handler.DisposeAsyncCount.ShouldBe(1);
        }
    }

    [Fact]
    public void Serialize_reports_runtime_type_for_unknown_events()
    {
        // Arrange
        var serializer = GeneratedIntegrationEventTestServices.CreateSerializer();
        var integrationEvent = new UnknownIntegrationEvent(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow());

        // Act
        Action serialize = () => serializer.Serialize(integrationEvent);
        var exception = serialize.ShouldThrow<NotSupportedException>();

        // Assert
        var eventTypeName = typeof(UnknownIntegrationEvent).FullName.ShouldNotBeNull();
        exception.Message.ShouldContain(eventTypeName, StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_rejects_an_unregistered_derived_event()
    {
        // Arrange
        var serializer = GeneratedIntegrationEventTestServices.CreateSerializer();
        var integrationEvent = new UnregisteredDerivedIntegrationEvent(
            Guid.CreateVersion7(),
            TimeProvider.System.GetUtcNow(),
            "Rio de Janeiro",
            "must not be dropped");

        // Act
        Action serialize = () => serializer.Serialize(integrationEvent);
        var exception = serialize.ShouldThrow<NotSupportedException>();

        // Assert
        var eventTypeName = typeof(UnregisteredDerivedIntegrationEvent).FullName.ShouldNotBeNull();
        exception.Message.ShouldContain(eventTypeName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_reports_unknown_envelope_event_type()
    {
        // Arrange
        using var host = GeneratedIntegrationEventTestServices.CreateConsumerHost();
        using var delivery = host.OpenDelivery();
        var publisher = delivery.Publisher;
        var integrationEvent = new TestIntegrationEvent(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow(), "unknown");
        var envelope = TestEventEnvelopeFactory.Create(integrationEvent, "{}", "unknown.event");

        // Act
        Func<Task> publish = async () => await publisher.Publish(envelope, CancellationToken.None);
        var exception = await publish.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain("unknown.event", StringComparison.Ordinal);
    }
}
