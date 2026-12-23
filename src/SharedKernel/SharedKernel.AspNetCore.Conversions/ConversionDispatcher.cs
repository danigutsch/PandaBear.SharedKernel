using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Sends the queued events to their targets: one background loop per target takes the events that waited, in order, so a slow or
/// failing target holds back only its own queue. A failure is counted for its target and logged without visitor data, and never stops
/// a loop. Stopping sends what is queued for at most <see cref="ConversionOptions.ShutdownTimeout"/>, then cancels and counts the rest.
/// It is registered only with a target, so a site without targets runs no background work.
/// </summary>
/// <param name="queues">The queues of the targets.</param>
/// <param name="options">The conversion settings.</param>
/// <param name="metrics">The counter of dropped events.</param>
/// <param name="timeProvider">The clock of the shutdown timeout.</param>
/// <param name="logger">The logger.</param>
internal sealed class ConversionDispatcher(
    ConversionQueues queues,
    IOptions<ConversionOptions> options,
    ConversionMetrics metrics,
    TimeProvider timeProvider,
    ILogger<ConversionDispatcher> logger) : IHostedService, IDisposable
{
    private const int MaximumBatch = 100;

    private readonly CancellationTokenSource _abort = new();
    private Task? _sending;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A target has a blank name, or two targets have the same name.</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var abort = _abort.Token;
        _sending = Task.WhenAll(queues.All.Select(queue => Task.Run(async () => await SendQueued(queue, abort).ConfigureAwait(false), CancellationToken.None)));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        queues.Close();
        if (_sending is not null)
        {
            try
            {
                await _sending.WaitAsync(options.Value.ShutdownTimeout, timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                await _abort.CancelAsync().ConfigureAwait(false);
                await _sending.ConfigureAwait(false);
            }
        }

        foreach (var queue in queues.All)
        {
            var unsent = queue.TakeUnsent();
            if (unsent > 0)
            {
                metrics.Dropped(queue.Name, ConversionTelemetry.ShutdownReason, unsent);
                ConversionLog.UnsentAtShutdown(logger, unsent, queue.Name);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => _abort.Dispose();

    private async Task SendQueued(ConversionTargetQueue queue, CancellationToken abort)
    {
        var reader = queue.Reader;
        try
        {
            while (await reader.WaitToReadAsync(abort).ConfigureAwait(false))
            {
                while (!abort.IsCancellationRequested && Take(reader) is { Count: > 0 } batch)
                {
                    await Send(queue, batch, abort).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested)
        {
            // The dispatcher is stopping; its shutdown counts and logs what is still queued.
        }
    }

    private static List<ConversionDelivery> Take(ChannelReader<ConversionDelivery> reader)
    {
        var batch = new List<ConversionDelivery>();
        while (batch.Count < MaximumBatch && reader.TryRead(out var delivery))
        {
            batch.Add(delivery);
        }

        return batch;
    }

    private async Task Send(ConversionTargetQueue queue, List<ConversionDelivery> batch, CancellationToken abort)
    {
        try
        {
            await queue.Target.Send(batch, abort).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (abort.IsCancellationRequested)
        {
            queue.Abandon(batch.Count);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is { } statusCode)
        {
            metrics.Dropped(queue.Name, ConversionTelemetry.RejectedReason, batch.Count);
            ConversionLog.SendRejected(logger, queue.Name, (int)statusCode);
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or AccessViolationException))
        {
            metrics.Dropped(queue.Name, ConversionTelemetry.SendFailedReason, batch.Count);
            ConversionLog.SendFailed(logger, queue.Name, exception.GetType().FullName ?? exception.GetType().Name);
        }
    }
}
