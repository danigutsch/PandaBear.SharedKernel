namespace SharedKernel.Messaging.IntegrationEvents.SourceGenerator.Tests.Unit;

/// <summary>Tests that IntegrationEventMappingGenerator serializes mapped Protobuf messages as binary without JSON metadata.</summary>
public sealed class IntegrationEventMappingGeneratorProtobufTests
{
    [Fact]
    public void Mapped_protobuf_event_is_serialized_as_base64_without_JSON_metadata()
    {
        // Arrange
        const string source = """
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public sealed record TourCreatedDomainEvent(string Name) : IDomainEvent;

            public static class TourMappings
            {
                [IntegrationEventMapping]
                public static TourCreated Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    TourCreated.Create(eventId, occurredAt, domainEvent.Name);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate(
            "internal sealed class GeneratedIntegrationEventSerializer : global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventSerializer",
            "global::System.Convert.ToBase64String(global::Google.Protobuf.MessageExtensions.ToByteArray(typed))",
            "SerializePayload<TIntegrationEvent>",
            "global::SharedKernel.Messaging.EventPayloadEncoding.Base64, \"application/protobuf\"");
        generation.ShouldNotGenerate("JsonTypeInfo<");
    }

    [Fact]
    public void Mixed_JSON_and_protobuf_mappings_take_JSON_metadata_only_for_the_JSON_event()
    {
        // Arrange
        const string source = """
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public sealed record TourCreatedDomainEvent(string Name) : IDomainEvent;

            public sealed record OrderPlacedDomainEvent(string Number) : IDomainEvent;

            public sealed record InvoiceIssuedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "invoice.issued";
                public static int EventVersion => 1;
            }

            public static class Mappings
            {
                [IntegrationEventMapping]
                public static TourCreated Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    TourCreated.Create(eventId, occurredAt, domainEvent.Name);

                [IntegrationEventMapping]
                public static InvoiceIssuedIntegrationEvent Map(OrderPlacedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate(
            "JsonTypeInfo<global::Demo.InvoiceIssuedIntegrationEvent>",
            "ToByteArray(typed)",
            "JsonSerializer.Serialize(typed, jsonTypeInfo",
            "global::SharedKernel.Messaging.EventPayloadEncoding.Json, \"application/json\"");
        generation.ShouldNotGenerate("JsonTypeInfo<global::SharedKernel.Messaging.Protobuf.TestContracts.TourCreated>");
    }

    [Fact]
    public void Explicit_JSON_registration_keeps_a_mapped_protobuf_event_on_JSON()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public sealed record TourCreatedDomainEvent(string Name) : IDomainEvent;

            public static class Mappings
            {
                [IntegrationEventMapping]
                public static TourCreated Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    TourCreated.Create(eventId, occurredAt, domainEvent.Name);

                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventContract<TourCreated>(TourCreated.EventType, null!);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerate("JsonTypeInfo<global::SharedKernel.Messaging.Protobuf.TestContracts.TourCreated>");
        generation.ShouldNotGenerate(
            "ToByteArray",
            "SerializePayload");
    }

    [Fact]
    public void Protobuf_and_JSON_contracts_with_one_event_type_still_fail_the_duplicate_check()
    {
        // Arrange
        const string source = """
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public sealed record TourCreatedDomainEvent(string Name) : IDomainEvent;

            public sealed record LegacyTourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "test.tour.created";
                public static int EventVersion => 1;
            }

            public static class Mappings
            {
                [IntegrationEventMapping]
                public static TourCreated Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    TourCreated.Create(eventId, occurredAt, domainEvent.Name);

                [IntegrationEventMapping]
                public static LegacyTourCreatedIntegrationEvent MapLegacy(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerate("declare duplicate event type");
    }
}
