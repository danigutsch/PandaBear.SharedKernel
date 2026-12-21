using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Messaging.Protobuf.Tests.Unit;

/// <summary>A service provider and scope with the Protobuf consumer of <see cref="TourCreated"/> registered after the registrations that a starting state names.</summary>
internal sealed class ConsumerScenario : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;

    private ConsumerScenario(Action<IServiceCollection> registerBeforeConsumer)
    {
        var services = new ServiceCollection();
        registerBeforeConsumer(services);
        services.AddProtobufIntegrationEventConsumer<TourCreated, CapturingHandler<TourCreated>>();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
    }

    /// <summary>Gets the publisher that the scope resolves, which is the consumer's.</summary>
    public IEventEnvelopePublisher Publisher => _scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();

    /// <summary>Starts with only the consumer registered.</summary>
    public static ConsumerScenario WithConsumer() => new(static _ => { });

    /// <summary>Starts with <paramref name="inner"/> registered as the publisher before the consumer.</summary>
    /// <param name="inner">The publisher that the consumer hands other envelopes to.</param>
    public static ConsumerScenario WithPublisherBefore(IEventEnvelopePublisher inner) =>
        new(services => services.AddSingleton(inner));

    /// <summary>Starts with a <see cref="StaticRecordingEventEnvelopePublisher"/> registered by type, scoped, before the consumer.</summary>
    public static ConsumerScenario WithScopedPublisherBefore() =>
        new(static services => services.AddScoped<IEventEnvelopePublisher, StaticRecordingEventEnvelopePublisher>());

    /// <summary>Starts with generated code covering the <see cref="TourCreated"/> event type and no publisher before the consumer.</summary>
    public static ConsumerScenario WithGeneratedCoverage() =>
        new(static services => services.AddSingleton(new ProtobufGeneratedConsumer(TourCreated.EventType)));

    /// <summary>Starts with <paramref name="inner"/> registered as the publisher, then generated code covering the <see cref="TourCreated"/> event type, before the consumer.</summary>
    /// <param name="inner">The publisher that the consumer hands the covered envelopes to.</param>
    public static ConsumerScenario WithGeneratedCoverageAndPublisherBefore(IEventEnvelopePublisher inner) =>
        new(services =>
        {
            services.AddSingleton(inner);
            services.AddSingleton(new ProtobufGeneratedConsumer(TourCreated.EventType));
        });

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }
}
