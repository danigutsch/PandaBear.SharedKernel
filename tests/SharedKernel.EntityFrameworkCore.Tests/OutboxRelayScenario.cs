using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// An outbox relay on an in-memory outbox with a recording publisher, a clock stopped at <see cref="StartedAt" /> and one
/// enqueued message.
/// </summary>
internal sealed class OutboxRelayScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    private OutboxRelayScenario(RecordingEventEnvelopePublisher publisher, FakeTimeProvider time, ServiceProvider provider)
    {
        Publisher = publisher;
        Time = time;
        this.provider = provider;
    }

    /// <summary>The time at which the scenario's clock starts.</summary>
    public static DateTimeOffset StartedAt { get; } = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the publisher that the relay publishes through.</summary>
    public RecordingEventEnvelopePublisher Publisher { get; }

    /// <summary>Gets the clock of the relay and the outbox.</summary>
    public FakeTimeProvider Time { get; }

    /// <summary>Gets a relay from the provider.</summary>
    public EfIntegrationEventOutboxRelay<ConsumerOutboxDbContext> Relay =>
        provider.GetRequiredService<EfIntegrationEventOutboxRelay<ConsumerOutboxDbContext>>();

    /// <summary>Gets the only stored outbox message and fails when there is not exactly one.</summary>
    public IntegrationEventOutboxMessage Message => ConsumerMessagingTestServices.GetSingleOutboxMessage(provider);

    /// <summary>Creates the scenario with one pending message that has the given slug.</summary>
    public static async ValueTask<OutboxRelayScenario> WithPendingMessage(
        string slug,
        Action<IntegrationEventOutboxRelayOptions>? configureOptions = null,
        Action<IServiceCollection>? configureServices = null) =>
        await Create(new RecordingEventEnvelopePublisher(), slug, configureOptions, configureServices);

    /// <summary>Creates the scenario with one pending message whose publication fails with the given exception.</summary>
    public static async ValueTask<OutboxRelayScenario> WithFailingPublisher(
        Exception failure,
        string slug,
        Action<IntegrationEventOutboxRelayOptions>? configureOptions = null,
        Action<IServiceCollection>? configureServices = null) =>
        await Create(new RecordingEventEnvelopePublisher { Failure = failure }, slug, configureOptions, configureServices);

    private static async ValueTask<OutboxRelayScenario> Create(
        RecordingEventEnvelopePublisher publisher,
        string slug,
        Action<IntegrationEventOutboxRelayOptions>? configureOptions,
        Action<IServiceCollection>? configureServices)
    {
        var time = new FakeTimeProvider(StartedAt);
        var provider = ConsumerMessagingTestServices.CreateOutboxRelayProvider(
            publisher, time, configureOptions, configureServices: configureServices);
        var scenario = new OutboxRelayScenario(publisher, time, provider);
        try
        {
            await scenario.Enqueue(slug);
            return scenario;
        }
        catch
        {
            await scenario.DisposeAsync();
            throw;
        }
    }

    /// <summary>Enqueues one more message with the given slug.</summary>
    public async ValueTask Enqueue(string slug) =>
        await ConsumerMessagingTestServices.EnqueueConsumerTestIntegrationEvent(provider, slug);

    /// <summary>Claims the only message for another relay until the given time.</summary>
    public void ClaimPendingUntil(DateTimeOffset claimedUntil) =>
        ConsumerMessagingTestServices.ClaimSingleOutboxMessage(provider, claimedUntil);

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await provider.DisposeAsync();
}
