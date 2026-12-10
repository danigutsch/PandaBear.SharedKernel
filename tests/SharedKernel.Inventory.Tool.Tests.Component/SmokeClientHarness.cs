using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Owns an in-memory handler and the client over it, so a test can build a <see cref="SmokeClient"/> without leaking either.</summary>
internal sealed class SmokeClientHarness : IDisposable
{
    private readonly DelegateHttpMessageHandler handler;
    private readonly HttpClient http;

    /// <summary>Initializes the harness with a synchronous responder.</summary>
    /// <param name="respond">Answers each request.</param>
    internal SmokeClientHarness(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        handler = new(respond);
        http = new(handler, false);
    }

    /// <summary>Initializes the harness with an asynchronous responder.</summary>
    /// <param name="respond">Answers each request.</param>
    internal SmokeClientHarness(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        handler = new(respond);
        http = new(handler, false);
    }

    /// <summary>Builds a client over the handler.</summary>
    /// <param name="deadline">The per-request deadline.</param>
    /// <param name="maxBytes">The largest body that is kept.</param>
    internal SmokeClient Client(TimeSpan deadline, int maxBytes = 262_144) => new(http, deadline, "agent-one", maxBytes);

    /// <summary>Disposes the client and the handler.</summary>
    public void Dispose()
    {
        http.Dispose();
        handler.Dispose();
    }
}
