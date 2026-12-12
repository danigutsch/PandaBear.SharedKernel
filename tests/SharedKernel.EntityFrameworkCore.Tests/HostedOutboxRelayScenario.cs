using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Starts the hosted outbox relay of an in-memory context with one pending message, used by HostedOutboxRelayTests.
/// </summary>
internal sealed class HostedOutboxRelayScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    private HostedOutboxRelayScenario(ServiceProvider provider, RecordingEventEnvelopePublisher publisher)
    {
        this.provider = provider;
        Publisher = publisher;
    }

    /// <summary>Gets the publisher that records what the relay publishes.</summary>
    public RecordingEventEnvelopePublisher Publisher { get; }

    /// <summary>Creates the provider with the relay options and enqueues one message.</summary>
    /// <param name="configureOptions">The relay options of the context.</param>
    public static async ValueTask<HostedOutboxRelayScenario> Create(Action<IntegrationEventOutboxRelayOptions>? configureOptions = null)
    {
        var publisher = new RecordingEventEnvelopePublisher();
        var provider = ConsumerMessagingTestServices.CreateOutboxRelayProvider(publisher, TimeProvider.System, options =>
        {
            options.PollInterval = TimeSpan.FromMilliseconds(50);
            configureOptions?.Invoke(options);
        });
        try
        {
            await ConsumerMessagingTestServices.EnqueueConsumerTestIntegrationEvent(provider, "andes-hosted-2026");
            return new HostedOutboxRelayScenario(provider, publisher);
        }
        catch
        {
            await provider.DisposeAsync();
            throw;
        }
    }

    /// <summary>Starts the hosted relay and returns the task of its background loop.</summary>
    public async ValueTask<Task> Start()
    {
        await HostedRelay.StartAsync(TestContext.Current.CancellationToken);
        return HostedRelay.ExecuteTask.ShouldNotBeNull();
    }

    /// <summary>Waits until the relay published at least one envelope, or the timeout elapses.</summary>
    public async ValueTask<bool> WaitForPublication(TimeSpan timeout)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            while (Publisher.Published.Count == 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), timeoutSource.Token);
            }

            return true;
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Gets the hosted relay, a singleton that the provider owns and disposes.</summary>
    private BackgroundService HostedRelay => provider.GetServices<IHostedService>().OfType<BackgroundService>().ShouldHaveSingleItem();

    /// <summary>Gets whether the pending message is still unpublished.</summary>
    public bool MessageIsPending => ConsumerMessagingTestServices.GetSingleOutboxMessage(provider).PublishedAt is null;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await HostedRelay.StopAsync(CancellationToken.None);
        await provider.DisposeAsync();
    }
}
