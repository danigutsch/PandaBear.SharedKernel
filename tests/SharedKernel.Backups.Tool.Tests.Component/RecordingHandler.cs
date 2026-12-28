namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Accepts every request and records its address, authentication, and text.</summary>
internal sealed class RecordingHandler(List<string> sent) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        sent.Add($"{request.RequestUri} {request.Headers.Authorization} {await request.Content!.ReadAsStringAsync(cancellationToken)}");
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
    }
}
