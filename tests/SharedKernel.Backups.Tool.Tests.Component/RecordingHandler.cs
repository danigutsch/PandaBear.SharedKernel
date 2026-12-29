using System.Net;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Records the address, authentication, and text of every request and gives one answer.</summary>
internal sealed class RecordingHandler(List<string> sent, HttpStatusCode answer) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        sent.Add($"{request.RequestUri} {request.Headers.Authorization} {await request.Content!.ReadAsStringAsync(cancellationToken)}");
        return new HttpResponseMessage(answer);
    }
}
