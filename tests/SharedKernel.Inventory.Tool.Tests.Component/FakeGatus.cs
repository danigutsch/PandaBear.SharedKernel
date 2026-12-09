using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A stand-in for the external-endpoint API of Gatus: a bearer token, the result each endpoint last received and failure injection.</summary>
internal sealed class FakeGatus : IDisposable
{
    /// <summary>The token the fake accepts.</summary>
    internal const string Token = "gatus-fixture-token-0123456789abcdefghij";

    private readonly DelegateHttpMessageHandler handler;

    /// <summary>Creates the fake.</summary>
    internal FakeGatus() => handler = new(Handle);

    /// <summary>Gets the transport to hand to the operator.</summary>
    internal HttpMessageHandler Transport => handler;

    /// <summary>Gets every request in arrival order.</summary>
    internal List<GatusRequest> Requests { get; } = [];

    /// <summary>Gets the last reported result of each endpoint key.</summary>
    internal Dictionary<string, bool> Results { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the status that replaces the normal answer, or <see langword="null"/>.</summary>
    internal HttpStatusCode? Answer { get; set; }

    /// <summary>Gets or sets whether a request fails with a transport error.</summary>
    internal bool Fault { get; set; }

    /// <summary>Gets or sets whether a request never completes.</summary>
    internal bool Hang { get; set; }

    /// <inheritdoc />
    public void Dispose() => handler.Dispose();

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(new(request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentLength ?? 0));
        if (Fault)
        {
            throw new HttpRequestException("private transport failure");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (Answer is { } replaced)
        {
            return new HttpResponseMessage(replaced);
        }

        if (request.Headers.Authorization?.ToString() != "Bearer " + Token)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        var key = request.RequestUri.AbsolutePath["/api/v1/endpoints/".Length..^"/external".Length];
        Results[key] = request.RequestUri.Query == "?success=true";
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
