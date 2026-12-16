using Polly.CircuitBreaker;
using Polly.Timeout;

namespace SharedKernel.HttpClients;

/// <summary>Classifies the failures of an HTTP request and bounds the time and size of its response.</summary>
internal static class HttpTransportFailures
{
    /// <summary>Returns the largest response body that is read.</summary>
    internal static int GetResponseBodyLimit(HttpClient httpClient)
    {
        return (int)Math.Min(httpClient.MaxResponseContentBufferSize, HttpJsonBody.MaximumBytes);
    }

    /// <summary>Links <paramref name="ct"/> to the client timeout, or returns <see langword="null"/> when the client has none.</summary>
    internal static CancellationTokenSource? CreateResponseTimeoutSource(HttpClient httpClient, CancellationToken ct)
    {
        if (httpClient.Timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(httpClient.Timeout);
        return timeoutSource;
    }

    /// <summary>Returns whether <paramref name="exception"/> is a timeout.</summary>
    internal static bool IsTimeout(Exception exception)
    {
        return exception is OperationCanceledException or TimeoutException or TimeoutRejectedException;
    }

    /// <summary>Returns whether <paramref name="exception"/> is a transport failure.</summary>
    internal static bool IsTransportFailure(Exception exception)
    {
        return exception is HttpRequestException or BrokenCircuitException;
    }
}
