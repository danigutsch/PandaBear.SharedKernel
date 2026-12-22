using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Mediator.SourceGenerator;

namespace SharedKernel.Messaging.IntegrationEvents.SourceGenerator.Tests.Unit;

/// <summary>
/// Tests for IntegrationEventMappingGenerator output and diagnostics for registered contracts, handlers, and domain event mappings.
/// </summary>
public sealed class IntegrationEventMappingGeneratorTests
{
    private const string GeneratedAsyncScopeCreation =
        "await using var scope = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateAsyncScope(scopeFactory);";
    private const string GeneratedAsyncScopeFactoryCall = "CreateAsyncScope(scopeFactory)";
    private const string GeneratedSynchronousScopeCreation = "scopeFactory.CreateScope()";

    [Fact]
    public void Reports_missing_handler_for_registered_consumer_contract()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG001");
        generation.ShouldNotGenerateEnvelopeDelivery();
    }

    [Fact]
    public void Reports_duplicate_handlers_for_registered_consumer_contract()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed class FirstHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public sealed class SecondHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG002");
        generation.ShouldNotGenerateEnvelopeDelivery();
    }

    [Fact]
    public void Reports_duplicate_event_types_without_emitting_ambiguous_delivery()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.changed";
                public static int EventVersion => 1;
            }

            public sealed record TourUpdatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.changed";
                public static int EventVersion => 1;
            }

            public sealed class TourCreatedHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public sealed class TourUpdatedHandler : IIntegrationEventHandler<TourUpdatedIntegrationEvent>
            {
                public ValueTask Handle(TourUpdatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<TourUpdatedIntegrationEvent>(TourUpdatedIntegrationEvent.EventType, null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG003");
        generation.ShouldNotGenerateEnvelopeDelivery();
    }

    [Fact]
    public void Generates_identical_output_when_source_file_order_is_reversed()
    {
        // Arrange
        const string firstSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record AlphaIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "alpha.created";
                public static int EventVersion => 1;
            }

            public sealed class AlphaHandler : IIntegrationEventHandler<AlphaIntegrationEvent>
            {
                public ValueTask Handle(AlphaIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class AlphaRegistration
            {
                public static IServiceCollection AddAlpha(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<AlphaIntegrationEvent>(AlphaIntegrationEvent.EventType, null!);
            }
            """;
        const string secondSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record BetaIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "beta.created";
                public static int EventVersion => 1;
            }

            public sealed class BetaHandler : IIntegrationEventHandler<BetaIntegrationEvent>
            {
                public ValueTask Handle(BetaIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class BetaRegistration
            {
                public static IServiceCollection AddBeta(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<BetaIntegrationEvent>(BetaIntegrationEvent.EventType, null!);
            }
            """;

        // Act
        var forward = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([firstSource, secondSource])).GeneratedSource;
        var reverse = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([secondSource, firstSource])).GeneratedSource;

        // Assert
        reverse.ShouldBe(forward);
    }

    [Fact]
    public void Partial_handler_declarations_count_as_one_structural_handler()
    {
        // Arrange
        const string firstSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed partial class TourCreatedHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
            }
            """;
        const string secondSource = """
            namespace Demo;

            public sealed partial class TourCreatedHandler;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation([firstSource, secondSource]);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldNotReport("SKMSG001", "SKMSG002");
        generation.ShouldGenerate("GeneratedIntegrationEventEnvelopePublisher");
    }

    [Fact]
    public void One_concrete_handler_generates_direct_closed_registrations_for_two_events()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed record TourUpdatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.updated";
                public static int EventVersion => 1;
            }

            public sealed class TourEventsHandler :
                IIntegrationEventHandler<TourCreatedIntegrationEvent>,
                IIntegrationEventHandler<TourUpdatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) =>
                    ValueTask.CompletedTask;

                public ValueTask Handle(TourUpdatedIntegrationEvent integrationEvent, CancellationToken ct) =>
                    ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<TourUpdatedIntegrationEvent>(TourUpdatedIntegrationEvent.EventType, null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var concreteRegistrationCount = generation.GeneratedSource.Split(
            "TryAddScoped<global::Demo.TourEventsHandler>(services);",
            StringSplitOptions.None).Length - 1;

        // Assert
        generation.ShouldReportNothing();
        concreteRegistrationCount.ShouldBe(0);
        generation.ShouldGenerate(
            "String.Equals(envelope.EventType, global::Demo.TourCreatedIntegrationEvent.EventType",
            "String.Equals(envelope.EventType, global::Demo.TourUpdatedIntegrationEvent.EventType",
            "TryAddScoped<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Demo.TourCreatedIntegrationEvent>, global::Demo.TourEventsHandler>",
            "TryAddScoped<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Demo.TourUpdatedIntegrationEvent>, global::Demo.TourEventsHandler>",
            "IServiceScopeFactory scopeFactory",
            GeneratedAsyncScopeCreation,
            "GetRequiredService<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Demo.TourCreatedIntegrationEvent>>",
            "GetRequiredService<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Demo.TourUpdatedIntegrationEvent>>");
        generation.ShouldNotGenerate(
            GeneratedSynchronousScopeCreation,
            "GeneratedIntegrationEventHandlerForwarder");
    }

    [Fact]
    public void Multi_event_handler_generation_is_deterministic_when_source_file_order_is_reversed()
    {
        // Arrange
        const string firstSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record AlphaIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "alpha.created";
                public static int EventVersion => 1;
            }

            public sealed partial class CombinedHandler : IIntegrationEventHandler<AlphaIntegrationEvent>
            {
                public ValueTask Handle(AlphaIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class AlphaRegistration
            {
                public static IServiceCollection AddAlpha(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<AlphaIntegrationEvent>(AlphaIntegrationEvent.EventType, null!);
            }
            """;
        const string secondSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record BetaIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "beta.created";
                public static int EventVersion => 1;
            }

            public sealed partial class CombinedHandler : IIntegrationEventHandler<BetaIntegrationEvent>
            {
                public ValueTask Handle(BetaIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class BetaRegistration
            {
                public static IServiceCollection AddBeta(IServiceCollection services) =>
                    services.AddIntegrationEventConsumer<BetaIntegrationEvent>(BetaIntegrationEvent.EventType, null!);
            }
            """;

        // Act
        var forward = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([firstSource, secondSource]));
        var reverse = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([secondSource, firstSource]));

        // Assert
        forward.ShouldReportNothing();
        reverse.ShouldReportNothing();
        reverse.GeneratedSource.ShouldBe(forward.GeneratedSource);
        forward.ShouldGenerate(
            "global::Demo.AlphaIntegrationEvent.EventType",
            "global::Demo.BetaIntegrationEvent.EventType");
    }

    [Fact]
    public void Inaccessible_and_open_generic_handler_containers_do_not_enable_delivery()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record PrivateContainerIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "private.container";
                public static int EventVersion => 1;
            }

            public sealed record GenericContainerIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "generic.container";
                public static int EventVersion => 1;
            }

            public sealed record FileLocalContainerIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "file-local.container";
                public static int EventVersion => 1;
            }

            public static class PublicContainer
            {
                private static class PrivateContainer
                {
                    public sealed class Handler : IIntegrationEventHandler<PrivateContainerIntegrationEvent>
                    {
                        public ValueTask Handle(PrivateContainerIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
                    }
                }
            }

            public static class GenericContainer<T>
            {
                public sealed class Handler : IIntegrationEventHandler<GenericContainerIntegrationEvent>
                {
                    public ValueTask Handle(GenericContainerIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
                }
            }

            file static class FileLocalContainer
            {
                public sealed class Handler : IIntegrationEventHandler<FileLocalContainerIntegrationEvent>
                {
                    public ValueTask Handle(FileLocalContainerIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
                }
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventConsumer<PrivateContainerIntegrationEvent>(PrivateContainerIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<GenericContainerIntegrationEvent>(GenericContainerIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<FileLocalContainerIntegrationEvent>(FileLocalContainerIntegrationEvent.EventType, null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG001", 3);
        generation.ShouldNotGenerateEnvelopeDelivery();
    }

    [Fact]
    public void Duplicate_mapping_pairs_report_one_stable_error_and_emit_no_ambiguous_dispatcher()
    {
        // Arrange
        const string firstSource = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public static class AlphaMappings
            {
                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        const string secondSource = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public static class BetaMappings
            {
                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
            }
            """;

        // Act
        var forward = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([firstSource, secondSource]));
        var reverse = GeneratorTestHarness.RunGenerator(
            GeneratorTestHarness.CreateCompilation([secondSource, firstSource]));
        var forwardDiagnostic = forward.Diagnostics("SKMSG005").ShouldHaveSingleItem();
        var reverseDiagnostic = reverse.Diagnostics("SKMSG005").ShouldHaveSingleItem();

        // Assert
        var forwardMessage = forwardDiagnostic.GetMessage(CultureInfo.InvariantCulture);
        var reverseMessage = reverseDiagnostic.GetMessage(CultureInfo.InvariantCulture);
        forwardMessage.ShouldContain("global::Demo.AlphaMappings.Map", StringComparison.Ordinal);
        forwardMessage.ShouldContain("global::Demo.BetaMappings.Map", StringComparison.Ordinal);
        reverseMessage.ShouldBe(forwardMessage);
        reverse.GeneratedSource.ShouldBe(forward.GeneratedSource);
        forward.ShouldNotGenerate(
            "GeneratedIntegrationEventDomainEventDispatcher",
            "AlphaMappings.Map",
            "BetaMappings.Map");
    }

    [Fact]
    public void Unrelated_same_name_methods_are_not_integration_event_registrations()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public static class UnrelatedRegistrationMethods
            {
                public static IServiceCollection AddIntegrationEventContract<TIntegrationEvent>(IServiceCollection services)
                    where TIntegrationEvent : IIntegrationEvent => services;

                public static IServiceCollection AddIntegrationEventConsumer<TIntegrationEvent>(IServiceCollection services)
                    where TIntegrationEvent : IIntegrationEvent => services;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    UnrelatedRegistrationMethods.AddIntegrationEventContract<TourCreatedIntegrationEvent>(services);
                    UnrelatedRegistrationMethods.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(services);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateNoSources();
    }

    [Fact]
    public void Reports_invalid_registered_contracts_without_emitting_unsafe_cases()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record ValidIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "valid.event";
                public static int EventVersion => 1;
            }

            public interface InterfaceIntegrationEvent : IIntegrationEvent;

            public abstract class AbstractIntegrationEvent : IIntegrationEvent
            {
                public static string EventType => "abstract.event";
                public static int EventVersion => 1;
                public abstract Guid EventId { get; }
                public abstract DateTimeOffset OccurredAt { get; }
            }

            public static class PrivateContainer
            {
                private sealed record HiddenIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
                {
                    public static string EventType => "hidden.event";
                    public static int EventVersion => 1;
                }

                public static IServiceCollection AddHidden(IServiceCollection services) =>
                    services.AddIntegrationEventContract<HiddenIntegrationEvent>("hidden.event", null!);
            }

            public sealed record OpenIntegrationEvent<T>(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "open.event";
                public static int EventVersion => 1;
            }

            file sealed record FileLocalIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "file-local.event";
                public static int EventVersion => 1;
            }

            public sealed record NullableIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "nullable.event";
                public static int EventVersion => 1;
            }

            file static class FileLocalContractContainer
            {
                public sealed record NestedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
                {
                    public static string EventType => "nested-file-local.event";
                    public static int EventVersion => 1;
                }

                public static IServiceCollection AddNested(IServiceCollection services) =>
                    services.AddIntegrationEventContract<NestedIntegrationEvent>(NestedIntegrationEvent.EventType, null!);
            }

            file sealed record FileLocalPayload(string Value);

            public sealed record PayloadIntegrationEvent<TPayload>(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "payload.event";
                public static int EventVersion => 1;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging<T>(IServiceCollection services)
                {
                    services.AddIntegrationEventContract<ValidIntegrationEvent>(ValidIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<InterfaceIntegrationEvent>("interface.event", null!);
                    services.AddIntegrationEventContract<AbstractIntegrationEvent>(AbstractIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventContract<OpenIntegrationEvent<T>>(OpenIntegrationEvent<T>.EventType, null!);
                    services.AddIntegrationEventContract<FileLocalIntegrationEvent>(FileLocalIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventContract<NullableIntegrationEvent?>(NullableIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventContract<PayloadIntegrationEvent<FileLocalPayload>>(PayloadIntegrationEvent<FileLocalPayload>.EventType, null!);
                    PrivateContainer.AddHidden(services);
                    return FileLocalContractContainer.AddNested(services);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var diagnostics = generation.Diagnostics("SKMSG006");

        // Assert
        diagnostics.ShouldHaveCount(8);
        diagnostics.ShouldAllSatisfy(static diagnostic =>
        {
            diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
            diagnostic.Location.IsInSource.ShouldBeTrue();
        });
        generation.ShouldGenerate("global::Demo.ValidIntegrationEvent");
        generation.ShouldNotGenerate(
            "InterfaceIntegrationEvent",
            "AbstractIntegrationEvent",
            "HiddenIntegrationEvent",
            "OpenIntegrationEvent",
            "FileLocalIntegrationEvent",
            "NullableIntegrationEvent",
            "NestedIntegrationEvent",
            "PayloadIntegrationEvent",
            "GeneratedIntegrationEventEnvelopePublisher");
    }

    [Fact]
    public void Sealed_record_classes_and_record_structs_are_valid_registered_contracts()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public readonly record struct TourArchivedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.archived";
                public static int EventVersion => 1;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventContract<TourArchivedIntegrationEvent>(TourArchivedIntegrationEvent.EventType, null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldNotReport("SKMSG006");
        generation.ShouldGenerate(
            "global::Demo.TourCreatedIntegrationEvent",
            "global::Demo.TourArchivedIntegrationEvent");
    }

    [Fact]
    public void Exact_registration_API_with_an_inferred_type_argument_is_discovered()
    {
        // Arrange
        const string source = """
            using System.Text.Json.Serialization.Metadata;
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed class TourCreatedHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(
                    IServiceCollection services,
                    JsonTypeInfo<TourCreatedIntegrationEvent> jsonTypeInfo) =>
                    services.AddIntegrationEventConsumer(TourCreatedIntegrationEvent.EventType, jsonTypeInfo);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerate(
            "GeneratedIntegrationEventEnvelopePublisher",
            "JsonTypeInfo<global::Demo.TourCreatedIntegrationEvent>");
    }

    [Fact]
    public void Generates_duplicate_event_type_validation_for_closed_contracts()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.changed";
                public static int EventVersion => 1;
            }

            public sealed record TourUpdatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.changed";
                public static int EventVersion => 1;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(
                        TourCreatedIntegrationEvent.EventType,
                        null!);
                    services.AddIntegrationEventContract<TourUpdatedIntegrationEvent>(
                        TourUpdatedIntegrationEvent.EventType,
                        null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate(
            "declare duplicate event type",
            "TourCreatedIntegrationEvent.EventType",
            "TourUpdatedIntegrationEvent.EventType");
    }

    [Fact]
    public void Contract_registration_does_not_enable_envelope_delivery_when_a_handler_exists()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed class TourCreatedIntegrationEventHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
            {
                public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) =>
                    ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(
                        TourCreatedIntegrationEvent.EventType,
                        null!);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerate("GeneratedIntegrationEventSerializer");
        generation.ShouldNotGenerateEnvelopeDelivery();
    }

    [Fact]
    public void Envelope_publisher_takes_only_consumed_contract_type_info_when_the_assembly_also_produces()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public sealed record BrandingChangedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "branding.changed";
                public static int EventVersion => 1;
            }

            public sealed class BrandingChangedIntegrationEventHandler : IIntegrationEventHandler<BrandingChangedIntegrationEvent>
            {
                public ValueTask Handle(BrandingChangedIntegrationEvent integrationEvent, CancellationToken ct) =>
                    ValueTask.CompletedTask;
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventConsumer<BrandingChangedIntegrationEvent>(BrandingChangedIntegrationEvent.EventType, null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var generatedSource = generation.GeneratedSource;
        var publisherSource = generatedSource[generatedSource.IndexOf("class GeneratedIntegrationEventEnvelopePublisher", StringComparison.Ordinal)..];
        var unreadParameterWarnings = generation.OutputCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => string.Equals(diagnostic.Id, "CS9113", StringComparison.Ordinal))
            .ToArray();

        // Assert
        unreadParameterWarnings.ShouldBeEmpty();
        publisherSource.ShouldContain("JsonTypeInfo<global::Demo.BrandingChangedIntegrationEvent>", StringComparison.Ordinal);
        publisherSource.ShouldNotContain("JsonTypeInfo<global::Demo.TourCreatedIntegrationEvent>", StringComparison.Ordinal);
    }

    [Fact]
    public void Serializer_matches_registered_base_and_derived_contracts_by_exact_runtime_type()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public record BaseIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.base";
                public static int EventVersion => 1;
            }

            public sealed record DerivedIntegrationEvent(
                Guid EventId,
                DateTimeOffset OccurredAt,
                string Details) : BaseIntegrationEvent(EventId, OccurredAt);

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services)
                {
                    services.AddIntegrationEventContract<BaseIntegrationEvent>(BaseIntegrationEvent.EventType, null!);
                    services.AddIntegrationEventContract<DerivedIntegrationEvent>("tour.derived", null!);
                    return services;
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate(
            "global::Demo.BaseIntegrationEvent typed when integrationEvent.GetType() == typeof(global::Demo.BaseIntegrationEvent)",
            "global::Demo.DerivedIntegrationEvent typed when integrationEvent.GetType() == typeof(global::Demo.DerivedIntegrationEvent)");
    }

    [Fact]
    public void Combined_generators_register_only_the_transactional_outbox_dispatcher()
    {
        // Arrange
        const string source = """
            using SharedKernel.Domain;
            using SharedKernel.Mediator;
            using SharedKernel.Messaging.IntegrationEvents;
            using Microsoft.Extensions.DependencyInjection;

            [assembly: MediatorModule]

            namespace Demo
            {
                public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

                public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
                {
                    public static string EventType => "tour.created";

                    public static int EventVersion => 1;
                }

                public sealed class TourCreatedIntegrationEventHandler : IIntegrationEventHandler<TourCreatedIntegrationEvent>
                {
                    public ValueTask Handle(TourCreatedIntegrationEvent integrationEvent, CancellationToken ct) => ValueTask.CompletedTask;
                }

                public static class TourMappings
                {
                    [IntegrationEventMapping]
                    public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                        new(eventId, occurredAt, domainEvent.TourId);
                }

                public static class IntegrationEventRegistration
                {
                    public static IServiceCollection AddTourIntegrationEvents(IServiceCollection services)
                    {
                        return services.AddIntegrationEventConsumer<TourCreatedIntegrationEvent>(
                            TourCreatedIntegrationEvent.EventType,
                            null!);
                    }
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(
            compilation,
            new IntegrationEventMappingGenerator(),
            new MediatorGenerator());
        var dispatcherRegistrations = generation.RunResult.Results
            .SelectMany(static result => result.GeneratedSources)
            .SelectMany(static generatedSource => generatedSource.SourceText.Lines)
            .Select(static line => line.ToString())
            .Where(static line =>
                line.Contains("ServiceCollectionDescriptorExtensions.TryAdd", StringComparison.Ordinal) &&
                line.Contains("IDomainEventDispatcher", StringComparison.Ordinal))
            .ToArray();
        var generatedIntegrationEvents = generation.GeneratedSource;
        var generatedAppMediator = generation.RunResult.Results
            .SelectMany(static result => result.GeneratedSources)
            .Where(static source => string.Equals(
                source.HintName,
                "SharedKernel.Mediator.Generated.AppMediator.g.cs",
                StringComparison.Ordinal))
            .Select(static source => source.SourceText.ToString())
            .ShouldHaveSingleItem();
        var generatedRoot = CSharpSyntaxTree.ParseText(
            generatedIntegrationEvents,
            cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        var generatedTypes = generatedRoot.DescendantNodes().OfType<TypeDeclarationSyntax>().ToArray();
        var topLevelTypeCount = generatedTypes.Count(static type =>
            type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax);
        var nestedTypeCount = generatedTypes.Length - topLevelTypeCount;
        var registrationMethodCount = generatedRoot.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Count(static method => method.Identifier.ValueText.StartsWith("Add", StringComparison.Ordinal));
        var serviceProviderSiteCount = generatedIntegrationEvents.Split("IServiceProvider").Length - 1
            + generatedIntegrationEvents.Split("GetRequiredService").Length - 1;
        var scopeCreationSiteCount = generatedIntegrationEvents.Split(GeneratedAsyncScopeFactoryCall).Length - 1;
        var runtimeRecoveryTypeCount = generatedTypes.Count(static type =>
            type.Identifier.ValueText.EndsWith("Registration", StringComparison.Ordinal) ||
            type.Identifier.ValueText.EndsWith("Registry", StringComparison.Ordinal) ||
            type.Identifier.ValueText.EndsWith("Factory", StringComparison.Ordinal) ||
            type.Identifier.ValueText.EndsWith("Wrapper", StringComparison.Ordinal) ||
            type.Identifier.ValueText.EndsWith("Forwarder", StringComparison.Ordinal));

        // Assert
        generation.ShouldGenerate(
            "GeneratedIntegrationEventSerializer",
            "GeneratedIntegrationEventEnvelopePublisher",
            "JsonTypeInfo<global::Demo.TourCreatedIntegrationEvent>",
            "IIntegrationEventHandler<global::Demo.TourCreatedIntegrationEvent>",
            "GetRequiredService<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Demo.TourCreatedIntegrationEvent>>",
            GeneratedAsyncScopeCreation);
        generation.ShouldNotGenerate(
            "IServiceProvider",
            GeneratedSynchronousScopeCreation,
            "GeneratedIntegrationEventHandlerForwarder",
            "ContractRegistration",
            "Dictionary");
        generatedAppMediator.ShouldNotContain("IServiceProvider", StringComparison.Ordinal);
        generatedAppMediator.ShouldNotContain("GetRequiredService", StringComparison.Ordinal);
        generatedAppMediator.ShouldNotContain("CreateScope", StringComparison.Ordinal);
        topLevelTypeCount.ShouldBe(4);
        nestedTypeCount.ShouldBe(0);
        registrationMethodCount.ShouldBe(1);
        serviceProviderSiteCount.ShouldBe(1);
        scopeCreationSiteCount.ShouldBe(1);
        runtimeRecoveryTypeCount.ShouldBe(0);
        var dispatcherRegistration = dispatcherRegistrations.ShouldHaveSingleItem();
        dispatcherRegistration.ShouldContain("CompositeDomainEventDispatcher", StringComparison.Ordinal);
        generation.ShouldGenerate(
            "IDomainEventDispatchHandler, global::SharedKernel.Messaging.IntegrationEvents.Generated.GeneratedIntegrationEventDomainEventDispatcher");
    }

    [Fact]
    public void Generates_domain_dispatcher_for_mapping_methods()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";

                public static int EventVersion => 1;
            }

            public static class TourMappings
            {
                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate(
            "GeneratedIntegrationEventDomainEventDispatcher",
            "Handle(global::SharedKernel.Domain.IDomainEvent domainEvent",
            "Demo.TourCreatedDomainEvent typedDomainEvent",
            "outbox.Enqueue(",
            "IDomainEventIntegrationEventOutbox outbox",
            "CompositeDomainEventDispatcher",
            "TryAddEnumerable",
            "TryAddScoped<global::SharedKernel.Domain.IDomainEventDispatcher",
            "ServiceDescriptor.Scoped<global::SharedKernel.Domain.IDomainEventDispatchHandler",
            "IDomainEventDispatchHandler");
        generation.ShouldNotGenerate(
            "TryAddSingleton<global::SharedKernel.Domain.IDomainEventDispatcher",
            "IDomainEventHandler<");
    }

    [Fact]
    public void Reports_malformed_mapping_methods_at_the_attribute_without_emitting_dispatcher_code()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";

                public static int EventVersion => 1;
            }

            public static class TourMappings
            {
                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent MissingTimestamp(TourCreatedDomainEvent domainEvent, Guid eventId) =>
                    new(eventId, DateTimeOffset.UtcNow, domainEvent.TourId);

                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent WrongIdentifier(TourCreatedDomainEvent domainEvent, string eventId, DateTimeOffset occurredAt) =>
                    new(Guid.Empty, occurredAt, domainEvent.TourId);

                [IntegrationEventMapping]
                public TourCreatedIntegrationEvent Instance(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);

                [IntegrationEventMapping]
                public static TIntegrationEvent Generic<TIntegrationEvent>(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt)
                    where TIntegrationEvent : IIntegrationEvent => throw new NotSupportedException();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var diagnostics = generation.Diagnostics("SKMSG004");

        // Assert
        diagnostics.ShouldHaveCount(4);
        foreach (var diagnostic in diagnostics)
        {
            diagnostic.Severity.ShouldBe(DiagnosticSeverity.Error);
            diagnostic.Location.IsInSource.ShouldBeTrue();
            var sourceTree = diagnostic.Location.SourceTree.ShouldNotBeNull();
            var locationText = sourceTree.GetText(TestContext.Current.CancellationToken)
                .ToString(diagnostic.Location.SourceSpan);
            locationText.ShouldBe("IntegrationEventMapping");
        }
        generation.ShouldGenerateNoSources();
    }

    [Fact]
    public void Reports_private_mapping_methods_at_the_attribute()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";

                public static int EventVersion => 1;
            }

            public static class TourMappings
            {
                [IntegrationEventMapping]
                private static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var diagnostic = generation.Diagnostics("SKMSG004").ShouldHaveSingleItem();

        // Assert
        diagnostic.Location.IsInSource.ShouldBeTrue();
        generation.ShouldGenerateNoSources();
    }

    [Fact]
    public void Reports_static_virtual_interface_mapping_methods()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public interface ITourMappings
            {
                [IntegrationEventMapping]
                static virtual TourCreatedIntegrationEvent Map(
                    TourCreatedDomainEvent domainEvent,
                    Guid eventId,
                    DateTimeOffset occurredAt) => new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerateNoSources();
        generation.ShouldReport("SKMSG004", 1);
    }

    [Fact]
    public void Dispatches_base_and_derived_event_mappings_by_exact_runtime_type()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public record BaseDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record DerivedDomainEvent(Guid TourId) : BaseDomainEvent(TourId);

            public sealed record BaseIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.base";
                public static int EventVersion => 1;
            }

            public sealed record DerivedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.derived";
                public static int EventVersion => 1;
            }

            public static class TourMappings
            {
                [IntegrationEventMapping]
                public static BaseIntegrationEvent MapBase(BaseDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);

                [IntegrationEventMapping]
                public static DerivedIntegrationEvent MapDerived(DerivedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerate(
            "when domainEvent.GetType() == typeof(global::Demo.BaseDomainEvent)",
            "when domainEvent.GetType() == typeof(global::Demo.DerivedDomainEvent)");
    }

    [Fact]
    public void Emits_global_escaped_identifiers()
    {
        // Arrange
        const string source = """
            namespace @event;

            public sealed record @class(Guid TourId) : IDomainEvent;

            public sealed record @struct(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public static class @internal
            {
                [IntegrationEventMapping]
                public static @struct @return(@class domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldCompile();
        generation.ShouldGenerate("global::@event.@internal.@return");
    }

    [Fact]
    public void Ignores_unsafe_mapping_shapes()
    {
        // Arrange
        const string source = """
            #nullable enable
            namespace Demo;

            public sealed record FirstDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record SecondDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record ThirdDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record FourthDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record FifthDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record FirstIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.first";
                public static int EventVersion => 1;
            }

            public sealed record SecondIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.second";
                public static int EventVersion => 1;
            }

            public static class GenericMappings<T>
            {
                [IntegrationEventMapping]
                public static FirstIntegrationEvent Map(FirstDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }

            public interface IAbstractMappings
            {
                [IntegrationEventMapping]
                static abstract SecondIntegrationEvent Map(SecondDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt);
            }

            public static class NullableMappings
            {
                [IntegrationEventMapping]
                public static FirstIntegrationEvent? Map(ThirdDomainEvent? domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent!.TourId);
            }

            public static class RefMappings
            {
                [IntegrationEventMapping]
                public static SecondIntegrationEvent Map(ref FourthDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }

            public static class OuterMappings
            {
                private static class HiddenMappings
                {
                    [IntegrationEventMapping]
                    public static SecondIntegrationEvent Map(FifthDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                        new(eventId, occurredAt, domainEvent.TourId);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerateNoSources();
        generation.ShouldReport("SKMSG004", 5);
    }

    [Fact]
    public void Reports_non_concrete_domain_event_mapping_parameters()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public interface IAbstractDomainEvent : IDomainEvent { }
            public abstract record AbstractDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record IntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
            {
                public static string EventType => "tour.abstract";
                public static int EventVersion => 1;
            }

            public static class Mappings
            {
                [IntegrationEventMapping]
                public static IntegrationEvent MapInterface(
                    IAbstractDomainEvent domainEvent,
                    Guid eventId,
                    DateTimeOffset occurredAt) => new(eventId, occurredAt);

                [IntegrationEventMapping]
                public static IntegrationEvent MapAbstract(
                    AbstractDomainEvent domainEvent,
                    Guid eventId,
                    DateTimeOffset occurredAt) => new(eventId, occurredAt);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldGenerateNoSources();
        generation.ShouldReport("SKMSG004", 2);
        generation.ShouldCompile();
    }

    [Fact]
    public void Reports_non_concrete_integration_event_returns_as_errors()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;
            public sealed record TourUpdatedDomainEvent(Guid TourId) : IDomainEvent;
            public interface ITourCreatedIntegrationEvent : IIntegrationEvent;
            public abstract record AbstractTourUpdatedIntegrationEvent : IIntegrationEvent
            {
                public static string EventType => "tour.updated";
                public static int EventVersion => 1;
            }

            public static class TourMappings
            {
                [IntegrationEventMapping]
                public static ITourCreatedIntegrationEvent Map(
                    TourCreatedDomainEvent domainEvent,
                    Guid eventId,
                    DateTimeOffset occurredAt) => throw new NotSupportedException();

                [IntegrationEventMapping]
                public static AbstractTourUpdatedIntegrationEvent Map(
                    TourUpdatedDomainEvent domainEvent,
                    Guid eventId,
                    DateTimeOffset occurredAt) => throw new NotSupportedException();
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);
        var diagnostics = generation.Diagnostics("SKMSG004");

        // Assert
        generation.ShouldGenerateNoSources();
        diagnostics.Length.ShouldBe(2);
        diagnostics.All(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ShouldBeTrue();
        diagnostics.All(static diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)
            .Contains("must be concrete, closed, accessible classes or structs", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void Reports_inaccessible_and_open_generic_mapping_containers_without_emitting_unsafe_dispatcher_cases()
    {
        // Arrange
        const string source = """
            using Microsoft.Extensions.DependencyInjection;

            namespace Demo;

            public sealed record TourCreatedDomainEvent(Guid TourId) : IDomainEvent;

            public sealed record TourCreatedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, Guid TourId) : IIntegrationEvent
            {
                public static string EventType => "tour.created";
                public static int EventVersion => 1;
            }

            public static class PublicContainer
            {
                private static class PrivateMappings
                {
                    [IntegrationEventMapping]
                    public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                        new(eventId, occurredAt, domainEvent.TourId);
                }
            }

            public static class GenericMappings<T>
            {
                [IntegrationEventMapping]
                public static TourCreatedIntegrationEvent Map(TourCreatedDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) =>
                    new(eventId, occurredAt, domainEvent.TourId);
            }

            public static class Registration
            {
                public static IServiceCollection AddMessaging(IServiceCollection services) =>
                    services.AddIntegrationEventContract<TourCreatedIntegrationEvent>(TourCreatedIntegrationEvent.EventType, null!);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunGenerator(compilation);

        // Assert
        generation.ShouldReport("SKMSG004", 2);
        generation.ShouldGenerate("GeneratedIntegrationEventSerializer");
        generation.ShouldNotGenerate(
            "GeneratedIntegrationEventDomainEventDispatcher",
            "PrivateMappings.Map",
            "GenericMappings");
    }
}
