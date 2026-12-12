using Google.Protobuf;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Messaging.Protobuf.Tests.Unit;

/// <summary>Tests delivery of Protobuf envelopes to handlers and the hand-off of other envelopes to the publisher registered before.</summary>
public sealed class ProtobufIntegrationEventConsumerTests
{
    private static readonly DateTimeOffset Occurred = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_123);

    [Fact]
    public async Task Publish_withprotobufenvelope_deliversthedeserializedeventtothehandler()
    {
        // Arrange
        CapturingHandler<TourCreated>.Handled.Clear();
        var integrationEvent = TourCreated.Create(Guid.NewGuid(), Occurred, "Alps");
        var services = new ServiceCollection().AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>()
            .Publish(ProtobufEnvelopes.ForProtobuf(integrationEvent), TestContext.Current.CancellationToken);

        // Assert
        CapturingHandler<TourCreated>.Handled.ShouldBe([integrationEvent]);
    }

    [Fact]
    public async Task Publish_withjsonenvelope_passesittothepublisherregisteredbefore()
    {
        // Arrange
        var inner = new RecordingEventEnvelopePublisher();
        var services = new ServiceCollection().AddSingleton<IEventEnvelopePublisher>(inner);
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var json = ProtobufEnvelopes.Create("other.created", "{}", EventPayloadEncoding.Json, "application/json");

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>().Publish(json, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([json]);
    }

    [Fact]
    public async Task Publish_withjsonenvelopeandascopedtypeinner_resolvestheinnerfromthecontainer()
    {
        // Arrange
        StaticRecordingEventEnvelopePublisher.Received.Clear();
        var services = new ServiceCollection().AddScoped<IEventEnvelopePublisher, StaticRecordingEventEnvelopePublisher>();
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var json = ProtobufEnvelopes.Create("other.created", "{}", EventPayloadEncoding.Json, "application/json");

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>().Publish(json, TestContext.Current.CancellationToken);

        // Assert
        StaticRecordingEventEnvelopePublisher.Received.ShouldBe([json]);
    }

    [Fact]
    public async Task Publish_withjsonenvelopeandnopublisherregisteredbefore_failswithanactionableerror()
    {
        // Arrange
        var services = new ServiceCollection().AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var json = ProtobufEnvelopes.Create("other.created", "{}", EventPayloadEncoding.Json, "application/json");
        Func<Task> act = async () => await publisher.Publish(json, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain("other.created", StringComparison.Ordinal);
        exception.Message.ShouldContain("AddGeneratedIntegrationEvents", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_withprotobufeventcoveredbygeneratedcode_passesittothegeneratedpublisher()
    {
        // Arrange
        CapturingHandler<TourCreated>.Handled.Clear();
        var inner = new RecordingEventEnvelopePublisher();
        var services = new ServiceCollection().AddSingleton<IEventEnvelopePublisher>(inner);
        services.AddSingleton(new ProtobufGeneratedConsumer(TourCreated.EventType));
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var envelope = ProtobufEnvelopes.ForProtobuf(TourCreated.Create(Guid.NewGuid(), Occurred, "Alps"));

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>().Publish(envelope, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([envelope]);
        CapturingHandler<TourCreated>.Handled.ShouldBeEmpty();
    }

    [Fact]
    public async Task Publish_withprotobufeventcoveredbygeneratedcodeandnopublisherregisteredbefore_failswithanactionableerror()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(new ProtobufGeneratedConsumer(TourCreated.EventType));
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var envelope = ProtobufEnvelopes.ForProtobuf(TourCreated.Create(Guid.NewGuid(), Occurred, "Alps"));
        Func<Task> act = async () => await publisher.Publish(envelope, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain("after AddGeneratedIntegrationEvents", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_withunregisteredprotobufeventtypeandapublisherregisteredbefore_passesittothatpublisher()
    {
        // Arrange
        var inner = new RecordingEventEnvelopePublisher();
        var services = new ServiceCollection().AddSingleton<IEventEnvelopePublisher>(inner);
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var unknown = ProtobufEnvelopes.Create("unknown.created", "CgA=", EventPayloadEncoding.Base64, ProtobufContentTypes.Payload);

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>().Publish(unknown, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([unknown]);
    }

    [Fact]
    public async Task Publish_withunregisteredprotobufeventtype_failswithanactionableerror()
    {
        // Arrange
        var services = new ServiceCollection().AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var unknown = ProtobufEnvelopes.Create("unknown.created", "CgA=", EventPayloadEncoding.Base64, ProtobufContentTypes.Payload);
        Func<Task> act = async () => await publisher.Publish(unknown, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.Message.ShouldContain("unknown.created", StringComparison.Ordinal);
        exception.Message.ShouldContain("AddProtobufIntegrationEventConsumer", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_withcorruptprotobufpayload_throwsinvalidprotocolbufferexception()
    {
        // Arrange
        var services = new ServiceCollection().AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var corrupt = ProtobufEnvelopes.Create(TourCreated.EventType, Convert.ToBase64String([0x0A, 0x7F]), EventPayloadEncoding.Base64, ProtobufContentTypes.Payload);
        Func<Task> act = async () => await publisher.Publish(corrupt, TestContext.Current.CancellationToken);

        // Act, Assert
        await act.ShouldThrow<InvalidProtocolBufferException>();
    }

    [Fact]
    public void AddProtobufIntegrationEventConsumer_twiceforoneeventtype_throwsinvalidoperationexception()
    {
        // Arrange
        var services = new ServiceCollection().AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        Func<object?> act = () => services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("test.tour.created", StringComparison.Ordinal);
    }

    [Fact]
    public void AddProtobufIntegrationEventConsumer_withnullservices_throwsargumentnullexception()
    {
        // Arrange
        Func<object?> act = () => ProtobufIntegrationEventConsumerServiceCollectionExtensions
            .AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>(null!);

        // Act, Assert
        act.ShouldThrow<ArgumentNullException>();
    }
}
