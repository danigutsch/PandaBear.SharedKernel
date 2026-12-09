using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A stand-in for a metrics store's text import endpoint that keeps what it receives and can refuse, fail or hang.</summary>
internal sealed class FakeMetricsStore : IDisposable
{
    private readonly DelegateHttpMessageHandler handler;

    /// <summary>Creates the fake.</summary>
    internal FakeMetricsStore() => handler = new(Handle);

    /// <summary>Gets the transport to hand to the operator.</summary>
    internal HttpMessageHandler Transport => handler;

    /// <summary>Gets the URL and body of every request.</summary>
    internal List<(string Url, string ContentType, string Body)> Requests { get; } = [];

    /// <summary>Gets or sets the status of the answer.</summary>
    internal HttpStatusCode Answer { get; set; } = HttpStatusCode.NoContent;

    /// <summary>Gets or sets whether a request fails with a transport error.</summary>
    internal bool Fault { get; set; }

    /// <summary>Gets or sets whether a request never completes.</summary>
    internal bool Hang { get; set; }

    /// <inheritdoc />
    public void Dispose() => handler.Dispose();

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add((request.RequestUri!.AbsoluteUri, request.Content!.Headers.ContentType!.MediaType!, await request.Content.ReadAsStringAsync(ct)));
        if (Fault)
        {
            throw new HttpRequestException("private store address");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        return new HttpResponseMessage(Answer) { Content = new StringContent("private store text") };
    }
}
