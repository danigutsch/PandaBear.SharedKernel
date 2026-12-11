using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Publishes pending integration-event outbox messages through a transport-neutral envelope publisher.
/// </summary>
/// <typeparam name="TContext">The DbContext type that owns the outbox table.</typeparam>
internal sealed class EfIntegrationEventOutboxRelay<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptionsMonitor<IntegrationEventOutboxRelayOptions> options)
    where TContext : DbContext
{
    /// <summary>Publishes one batch sized by the context's configured relay options and returns how many messages were published.</summary>
    public async ValueTask<int> PublishPending(CancellationToken ct) =>
        await PublishPending(options.Get(IntegrationEventOptionsNames.Relay<TContext>()).BatchSize, ct).ConfigureAwait(false);

    /// <summary>Claims up to <paramref name="batchSize" /> due messages, publishes them, and returns how many were published.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="batchSize"/> is zero or negative.</exception>
    internal async ValueTask<int> PublishPending(int batchSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var scope = scopeFactory.CreateAsyncScope();
        await using var scopeDisposal = scope.ConfigureAwait(false);
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();
        var publisher = scope.ServiceProvider.GetKeyedService<IEventEnvelopePublisher>(typeof(TContext))
            ?? scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var claimStrategy = scope.ServiceProvider.GetRequiredService<IIntegrationEventOutboxClaimStrategy<TContext>>();
        var relayOptions = options.Get(IntegrationEventOptionsNames.Relay<TContext>());
        var now = timeProvider.GetUtcNow();
        var claimedBy = Guid.CreateVersion7().ToString("N");
        var claimedUntil = now.Add(relayOptions.ClaimLeaseDuration);
        var messages = await claimStrategy.ClaimPending(dbContext, batchSize, now, claimedBy, claimedUntil, ct)
            .ConfigureAwait(false);

        if (messages.Length == 0)
        {
            return 0;
        }

        foreach (var message in messages)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await publisher.Publish(message.Envelope, ct).ConfigureAwait(false);
                message.MarkPublished(timeProvider.GetUtcNow());
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (ShouldRecordPublishFailure(exception, ct))
            {
                var attemptedAt = timeProvider.GetUtcNow();
                message.MarkPublishFailed(
                    attemptedAt,
                    attemptedAt.Add(GetRetryDelay(message.PublishAttempts)),
                    FormatPublishError(exception, relayOptions.StorePublishExceptionTypeOnly));
            }

            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return messages.Length;
    }

    private static TimeSpan GetRetryDelay(int failedAttempts)
    {
        var seconds = Math.Min(300, Math.Pow(2, Math.Min(failedAttempts, 8)));

        return TimeSpan.FromSeconds(seconds);
    }

    private static bool ShouldRecordPublishFailure(Exception exception, CancellationToken ct)
    {
        return exception is not OutOfMemoryException
            && exception is not StackOverflowException
            && exception is not ThreadAbortException
            && (exception is not OperationCanceledException || !ct.IsCancellationRequested);
    }

    private static string FormatPublishError(Exception exception, bool storeExceptionTypeOnly)
    {
        var message = storeExceptionTypeOnly ? null : exception.Message;
        if (string.IsNullOrWhiteSpace(message))
        {
            message = exception.GetType().FullName ?? exception.GetType().Name;
        }

        return message.Length <= IntegrationEventOutboxMessage.LastPublishErrorMaxLength
            ? message
            : message[..IntegrationEventOutboxMessage.LastPublishErrorMaxLength];
    }
}
