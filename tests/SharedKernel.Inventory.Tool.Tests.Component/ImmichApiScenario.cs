using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An Immich API client over a scripted handler: the client, the requests the handler recorded, and the disposal of both.</summary>
internal sealed class ImmichApiScenario : IDisposable
{
    private const string Instance = "http://immich.example.test:2283";
    private const string SessionToken = "fixture-token";

    private readonly HttpMessageHandler handler;
    private readonly HttpClient http;

    private ImmichApiScenario(HttpMessageHandler handler, string? bearer, List<(string Method, string Path, string? Body, string? Authorization)> requests)
    {
        this.handler = handler;
        http = new HttpClient(handler, disposeHandler: false);
        Api = new ImmichApi(http, new Uri(Instance)) { Bearer = bearer };
        Requests = requests;
    }

    /// <summary>Gets the client under test.</summary>
    public ImmichApi Api { get; }

    /// <summary>Gets the method, path, body and authorization of every request the client sent.</summary>
    public List<(string Method, string Path, string? Body, string? Authorization)> Requests { get; }

    /// <summary>Creates a client without a session whose every request is answered with the status and body.</summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="body">The JSON body of the answer.</param>
    public static ImmichApiScenario Answering(HttpStatusCode status, string body) => Create(status, body, null);

    /// <summary>Creates a client that holds the fixture session token and whose every request is answered with the status and body.</summary>
    /// <param name="status">The status of the answer.</param>
    /// <param name="body">The JSON body of the answer.</param>
    public static ImmichApiScenario SignedInAnswering(HttpStatusCode status, string body) => Create(status, body, SessionToken);

    /// <summary>Creates a client that holds the fixture session token and whose connection is broken.</summary>
    public static ImmichApiScenario SignedInOverABrokenConnection() =>
        new(new ThrowingHandler(new HttpRequestException("down")), SessionToken, []);

    /// <inheritdoc />
    public void Dispose()
    {
        http.Dispose();
        handler.Dispose();
    }

    private static ImmichApiScenario Create(HttpStatusCode status, string body, string? bearer)
    {
        var responding = new RespondingHandler(_ => (status, body));
        return new ImmichApiScenario(responding, bearer, responding.Requests);
    }
}
