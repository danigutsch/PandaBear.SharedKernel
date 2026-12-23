using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Writes a decision to the <see cref="IConsentRecordStore" /> when the application registered one. A store that fails, or does not
/// answer within <see cref="ConsentOptions.RecordTimeout" />, is counted and logged by exception type and never fails the visitor's
/// request; the endpoint then stores no consent for a decision that grants a category.
/// </summary>
internal sealed class ConsentRecorder(
    IServiceProvider services,
    IOptions<ConsentOptions> options,
    TimeProvider time,
    ConsentMetrics metrics,
    ILogger<ConsentRecorder> logger)
{
    private readonly IConsentRecordStore? _store = services.GetService<IConsentRecordStore>();

    /// <summary>Gets a value indicating whether the application registered a store.</summary>
    public bool HasStore => _store is not null;

    /// <summary>Records a decision.</summary>
    /// <param name="catalogVersion">The version of the current catalog.</param>
    /// <param name="granted">The categories the visitor granted.</param>
    /// <param name="action">What the visitor did.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    /// <param name="requestAborted">Cancelled when the visitor's request ends.</param>
    /// <returns>The id of the stored record, or <see langword="null"/> when there is no store or it did not store the record.</returns>
    /// <exception cref="OperationCanceledException">The visitor's request ended.</exception>
    public async ValueTask<string?> Record(string catalogVersion, ConsentCategory[] granted, ConsentAction action, DateTimeOffset decidedAt, CancellationToken requestAborted)
    {
        if (_store is null)
        {
            return null;
        }

        var settings = options.Value;
        var record = new ConsentRecord(ConsentRecord.NewId(), decidedAt, catalogVersion, granted, action, settings.NoticeVersion);
        using var waitOver = new CancellationTokenSource(settings.RecordTimeout, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(requestAborted, waitOver.Token);
        try
        {
            await _store.Record(record, stop.Token).AsTask().WaitAsync(stop.Token).ConfigureAwait(false);
            return record.Id;
        }
        catch (Exception exception) when (!requestAborted.IsCancellationRequested && exception is not (OutOfMemoryException or AccessViolationException))
        {
            var failure = exception is OperationCanceledException && waitOver.IsCancellationRequested ? typeof(TimeoutException) : exception.GetType();
            metrics.RecordFailed();
            ConsentLog.RecordNotStored(logger, failure.FullName ?? failure.Name);
            return null;
        }
    }
}
