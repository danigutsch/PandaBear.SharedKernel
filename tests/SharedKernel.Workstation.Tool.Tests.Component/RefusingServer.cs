using System.Net;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Records the authorization and the text of notifications without a network.</summary>
/// <param name="status">The answer to every request.</param>
internal sealed class RefusingServer(HttpStatusCode status) : HttpMessageHandler
{
    /// <summary>Gets the authorization and the text of every request.</summary>
    public List<string> Requests { get; } = [];

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add($"{request.Headers.Authorization}: {await request.Content!.ReadAsStringAsync(cancellationToken)}");
        return new HttpResponseMessage(status);
    }
}
