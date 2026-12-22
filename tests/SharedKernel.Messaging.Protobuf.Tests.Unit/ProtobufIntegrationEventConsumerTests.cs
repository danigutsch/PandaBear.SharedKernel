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
        await using var scenario = ConsumerScenario.WithConsumer();

        // Act
        await scenario.Publisher.Publish(ProtobufEnvelopes.ForProtobuf(integrationEvent), TestContext.Current.CancellationToken);

        // Assert
        CapturingHandler<TourCreated>.Handled.ShouldBe([integrationEvent]);
    }

    [Fact]
    public async Task Publish_withjsonenvelope_passesittothepublisherregisteredbefore()
    {
        // Arrange
        var inner = new RecordingEventEnvelopePublisher();
        await using var scenario = ConsumerScenario.WithPublisherBefore(inner);
        var json = ProtobufEnvelopes.OtherJson();

        // Act
        await scenario.Publisher.Publish(json, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([json]);
    }

    [Fact]
    public async Task Publish_withjsonenvelopeandascopedtypeinner_resolvestheinnerfromthecontainer()
    {
        // Arrange
        StaticRecordingEventEnvelopePublisher.Received.Clear();
        await using var scenario = ConsumerScenario.WithScopedPublisherBefore();
        var json = ProtobufEnvelopes.OtherJson();

        // Act
        await scenario.Publisher.Publish(json, TestContext.Current.CancellationToken);

        // Assert
        StaticRecordingEventEnvelopePublisher.Received.ShouldBe([json]);
    }

    [Fact]
    public async Task Publish_withjsonenvelopeandnopublisherregisteredbefore_failswithanactionableerror()
    {
        // Arrange
        await using var scenario = ConsumerScenario.WithConsumer();
        var json = ProtobufEnvelopes.OtherJson();
        Func<Task> act = async () => await scenario.Publisher.Publish(json, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.ShouldMention("other.created", "AddGeneratedIntegrationEvents");
    }

    [Fact]
    public async Task Publish_withprotobufeventcoveredbygeneratedcode_passesittothegeneratedpublisher()
    {
        // Arrange
        CapturingHandler<TourCreated>.Handled.Clear();
        var inner = new RecordingEventEnvelopePublisher();
        await using var scenario = ConsumerScenario.WithGeneratedCoverageAndPublisherBefore(inner);
        var envelope = ProtobufEnvelopes.ForProtobuf(TourCreated.Create(Guid.NewGuid(), Occurred, "Alps"));

        // Act
        await scenario.Publisher.Publish(envelope, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([envelope]);
        CapturingHandler<TourCreated>.Handled.ShouldBeEmpty();
    }

    [Fact]
    public async Task Publish_withprotobufeventcoveredbygeneratedcodeandnopublisherregisteredbefore_failswithanactionableerror()
    {
        // Arrange
        await using var scenario = ConsumerScenario.WithGeneratedCoverage();
        var envelope = ProtobufEnvelopes.ForProtobuf(TourCreated.Create(Guid.NewGuid(), Occurred, "Alps"));
        Func<Task> act = async () => await scenario.Publisher.Publish(envelope, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.ShouldMention("after AddGeneratedIntegrationEvents");
    }

    [Fact]
    public async Task Publish_withunregisteredprotobufeventtypeandapublisherregisteredbefore_passesittothatpublisher()
    {
        // Arrange
        var inner = new RecordingEventEnvelopePublisher();
        await using var scenario = ConsumerScenario.WithPublisherBefore(inner);
        var unknown = ProtobufEnvelopes.UnknownProtobuf();

        // Act
        await scenario.Publisher.Publish(unknown, TestContext.Current.CancellationToken);

        // Assert
        inner.Published.ShouldBe([unknown]);
    }

    [Fact]
    public async Task Publish_withunregisteredprotobufeventtype_failswithanactionableerror()
    {
        // Arrange
        await using var scenario = ConsumerScenario.WithConsumer();
        var unknown = ProtobufEnvelopes.UnknownProtobuf();
        Func<Task> act = async () => await scenario.Publisher.Publish(unknown, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<NotSupportedException>();

        // Assert
        exception.ShouldMention("unknown.created", "AddProtobufIntegrationEventConsumer");
    }

    [Fact]
    public async Task Publish_withcorruptprotobufpayload_throwsinvalidprotocolbufferexception()
    {
        // Arrange
        await using var scenario = ConsumerScenario.WithConsumer();
        var corrupt = ProtobufEnvelopes.CorruptTourCreated();
        Func<Task> act = async () => await scenario.Publisher.Publish(corrupt, TestContext.Current.CancellationToken);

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
        exception.ShouldMention("test.tour.created");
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
