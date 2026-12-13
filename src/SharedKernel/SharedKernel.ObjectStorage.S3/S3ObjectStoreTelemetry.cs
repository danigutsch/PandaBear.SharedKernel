using System.Diagnostics;
using OpenTelemetry;

namespace SharedKernel.ObjectStorage.S3;

/// <summary>Activity source for object-store operations.</summary>
/// <remarks>
/// Activities carry only the operation name and, after a failure, the exception type. Bucket, object key, URL and request identifiers are never tagged,
/// and downstream HTTP instrumentation is suppressed while an operation runs, so path-style S3 URLs cannot reach
/// exporters through HttpClient spans regardless of exporter order.
/// </remarks>
public static class S3ObjectStoreTelemetry
{
    /// <summary>Name of the activity source; <c>AddInstrumentation</c> traces it through its <c>SharedKernel.*</c> pattern.</summary>
    public const string Name = "SharedKernel.ObjectStorage.S3";

    /// <summary>Source of the operation activities.</summary>
    internal static ActivitySource ActivitySource { get; } = new(Name);

    /// <summary>Runs one operation inside a client activity, with downstream instrumentation suppressed.</summary>
    /// <remarks>
    /// An operation that throws ends its activity with an error status and the full exception type name as <c>error.type</c>; the
    /// exception message can name the endpoint, bucket or key and is never recorded. A cancellation the caller asked for is no error.
    /// </remarks>
    /// <param name="operation">The operation name.</param>
    /// <param name="work">The operation.</param>
    /// <param name="ct">The caller's cancellation token.</param>
    /// <typeparam name="T">The operation result type.</typeparam>
    /// <returns>The result of the operation.</returns>
    internal static async ValueTask<T> Trace<T>(string operation, Func<Task<T>> work, CancellationToken ct)
    {
        using var activity = ActivitySource.StartActivity($"object_storage.{operation}", ActivityKind.Client);
        activity?.SetTag("sharedkernel.object_storage.operation", operation);
        using var suppression = SuppressInstrumentationScope.Begin();
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            activity?.SetTag("error.type", exception.GetType().FullName);
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}
