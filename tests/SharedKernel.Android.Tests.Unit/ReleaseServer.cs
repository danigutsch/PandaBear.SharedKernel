using System.Net;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Answers requests for release metadata without a network.</summary>
internal sealed class ReleaseServer(HttpStatusCode status, string body) : HttpMessageHandler
{
    /// <summary>Gets the requests.</summary>
    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>Gets the failure of every request.</summary>
    public Exception? Failure { get; init; }

    /// <summary>Gets the address that answers, when it is another one.</summary>
    public Uri? Redirected { get; init; }

    /// <summary>Gets the end of the addresses that answer with an outage.</summary>
    public string? Outage { get; init; }

    /// <summary>Gets a value indicating whether no request ever gets an answer.</summary>
    public bool IsSilent { get; init; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Yield();
        Requests.Add(request);
        if (Failure is not null)
        {
            throw Failure;
        }

        if (IsSilent)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        if (Outage is not null && request.RequestUri!.AbsoluteUri.EndsWith(Outage, StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request };
        }

        request.RequestUri = Redirected ?? request.RequestUri;
        return new HttpResponseMessage(status) { Content = new StringContent(body), RequestMessage = request };
    }
}
