namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Answers notifications without a network, and records them.</summary>
/// <param name="answer">Answers a request.</param>
internal sealed class FakeNotifyServer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
    /// <summary>Gets the method, the address, the authorization, the media type, and the text of every request.</summary>
    public List<string> Requests { get; } = [];

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var text = await request.Content!.ReadAsStringAsync(cancellationToken);
        Requests.Add($"{request.Method} {request.RequestUri} {request.Headers.Authorization} {request.Content.Headers.ContentType?.MediaType} {text}");
        return answer(request);
    }
}
