namespace SharedKernel.Messaging.IntegrationEvents.SourceGenerator.Tests.Unit;

/// <summary>Tests that IntegrationEventMappingGenerator delivers Protobuf consumers registered with AddProtobufIntegrationEventConsumer.</summary>
public sealed class IntegrationEventMappingGeneratorProtobufConsumerTests
{
    [Fact]
    public void Protobuf_consumer_generates_a_binary_delivery_branch_without_JSON_metadata()
    {
        // Arrange
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Extensions.DependencyInjection;
            using SharedKernel.Messaging.Protobuf;
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public sealed class TourCreatedHandler : IIntegrationEventHandler<TourCreated>
            {
                public ValueTask Handle(TourCreated integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddProtobufIntegrationEventConsumer<TourCreated, TourCreatedHandler>();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldReportNothing();
        generation.ShouldGenerate(
            "internal sealed class GeneratedIntegrationEventEnvelopePublisher(",
            "envelope.PayloadEncoding == global::SharedKernel.Messaging.EventPayloadEncoding.Base64",
            "\"application/protobuf\", global::System.StringComparison.OrdinalIgnoreCase",
            "new global::SharedKernel.Messaging.Protobuf.TestContracts.TourCreated()",
            "global::Google.Protobuf.MessageExtensions.MergeFrom(integrationEvent,",
            "TryAddScoped<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::SharedKernel.Messaging.Protobuf.TestContracts.TourCreated>, global::Demo.TourCreatedHandler>",
            "new global::SharedKernel.Messaging.Protobuf.ProtobufGeneratedConsumer(global::SharedKernel.Messaging.Protobuf.TestContracts.TourCreated.EventType)",
            "ToByteArray(typed)");
        generation.ShouldNotGenerate("JsonTypeInfo<");
    }

    [Fact]
    public void Protobuf_consumer_without_a_handler_reports_the_missing_handler()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;
            using SharedKernel.Messaging.Protobuf;
            using SharedKernel.Messaging.Protobuf.TestContracts;

            namespace Demo;

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddProtobufIntegrationEventConsumer<TourCreated, NoHandler>();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG001");
        generation.ShouldNotGenerate("GeneratedIntegrationEventEnvelopePublisher");
    }

    [Fact]
    public void Protobuf_consumer_for_a_non_protobuf_event_reports_an_invalid_contract()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;
            using SharedKernel.Messaging.Protobuf;

            namespace Demo;

            public sealed record JsonOnlyIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "json.only";
                public static int EventVersion => 1;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddProtobufIntegrationEventConsumer<JsonOnlyIntegrationEvent, NoHandler>();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG006");
    }

    [Fact]
    public void JSON_and_protobuf_consumers_with_one_event_type_report_duplicate_event_types()
    {
        // Arrange
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Google.Protobuf;
            using Google.Protobuf.Reflection;
            using Microsoft.Extensions.DependencyInjection;
            using SharedKernel.Messaging.Protobuf;

            namespace Demo;

            public sealed record LegacyTourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "test.tour.created";
                public static int EventVersion => 1;
            }

            // A stand-in Protobuf message declared in source, because the generator reads the event type of a message from source only.
            public sealed class StubTourCreated : IIntegrationEvent, IMessage<StubTourCreated>
            {
                public static string EventType => "test.tour.created";
                public static int EventVersion => 1;
                public Guid EventId => Guid.Empty;
                public DateTimeOffset OccurredAt => DateTimeOffset.MinValue;
                public MessageDescriptor Descriptor => throw new NotSupportedException();
                public int CalculateSize() => throw new NotSupportedException();
                public void MergeFrom(CodedInputStream input) => throw new NotSupportedException();
                public void WriteTo(CodedOutputStream output) => throw new NotSupportedException();
                public void MergeFrom(StubTourCreated message) => throw new NotSupportedException();
                public StubTourCreated Clone() => throw new NotSupportedException();
                public bool Equals(StubTourCreated? other) => throw new NotSupportedException();
            }

            public sealed class LegacyTourCreatedHandler : IIntegrationEventHandler<LegacyTourCreatedIntegrationEvent>
            {
                public ValueTask Handle(LegacyTourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public sealed class StubTourCreatedHandler : IIntegrationEventHandler<StubTourCreated>
            {
                public ValueTask Handle(StubTourCreated integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventConsumer<LegacyTourCreatedIntegrationEvent>("test.tour.created", null!);
                    return services.AddProtobufIntegrationEventConsumer<StubTourCreated, StubTourCreatedHandler>();
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG003");
    }
}
