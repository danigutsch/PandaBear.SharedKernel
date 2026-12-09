using System.Net;
using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>authentik smoke</c> against an in-memory Authentik and a forward-authenticated host, and rejects any transcript that discloses a credential.</summary>
internal sealed class AuthentikSmokeFixture : IDisposable
{
    /// <summary>The break-glass password.</summary>
    internal const string BreakGlassPassword = "break-glass-secret-value";

    /// <summary>The synthetic declaration.</summary>
    internal const string Declaration = """
        version: 1
        server: https://auth.test
        applications:
          - slug: app-one
            clientId: client-one
            redirectUri: https://app.test/callback
        forwardAuth:
          - https://app.test/
        breakGlass:
          user: akadmin
          passwordRef: BREAK_GLASS_REF
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes an Authentik that has the declared application and a protected host.</summary>
    internal AuthentikSmokeFixture()
    {
        Server.AddClient("client-one", "client-secret-value", "https://app.test/callback");
        Secrets["BREAK_GLASS_REF"] = BreakGlassPassword;
    }

    /// <summary>Gets the identity provider.</summary>
    internal FakeAuthentikSignIn Server { get; } = new();

    /// <summary>Gets the environment that supplies the password.</summary>
    internal Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the forward-authenticated host answers anonymous requests itself.</summary>
    internal bool Unprotected { get; set; }

    /// <summary>Gets the requests that reached the forward-authenticated host.</summary>
    internal List<(string Method, string Path)> Upstream { get; } = [];

    /// <summary>Gets the metrics store that the declared store proofs ask.</summary>
    internal FakeStoreProofStore Store { get; } = new();

    /// <summary>Gets or sets a value indicating whether the metrics store does not answer until the request is cancelled.</summary>
    internal bool StoreHang { get; set; }

    /// <summary>Gets or sets a value indicating whether no server answers until the request is cancelled.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Gets every request method that was sent to any host.</summary>
    internal IEnumerable<string> Methods => Server.Requests.Select(static request => request.Method).Concat(Upstream.Select(static request => request.Method)).Distinct();

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The per-request deadline argument.</param>
    /// <param name="real">Uses the real transport and the real environment instead of the in-memory ones.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    internal async Task<(int ExitCode, string Output)> Run(string declaration = Declaration, string timeout = "5", bool real = false, bool missing = false)
    {
        var path = Path.Join(directory.Path, "private-authentik-smoke.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { AuthentikCommandLine.Create(null, null, real ? new AuthentikSmokeOperator() : new AuthentikSmokeOperator(Open, Secret)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["authentik", "smoke", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeStoreProofStore.Bearer, BreakGlassPassword, "wrong-secret", "csrf-", "session-", "authentik_session" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        transcript.ShouldNotContain("private-authentik-smoke", StringComparison.Ordinal);
        return (result, transcript);

        string? Secret(string reference)
        {
            SecretReads++;
            return Secrets.GetValueOrDefault(reference);
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler(async (request, ct) =>
            {
                if (Hang || StoreHang && request.RequestUri!.Host == FakeStoreProofStore.Host)
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                if (request.RequestUri!.Host == FakeStoreProofStore.Host)
                {
                    return Store.Handle(request);
                }

                return request.RequestUri!.Host == "app.test" ? Protected(request) : Server.Handle(request);
            });
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();

    private HttpResponseMessage Protected(HttpRequestMessage request)
    {
        Upstream.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
        var response = new HttpResponseMessage(Unprotected ? HttpStatusCode.OK : HttpStatusCode.Found);
        if (!Unprotected)
        {
            response.Headers.TryAddWithoutValidation("Location", "https://auth.test/application/o/authorize/?client_id=proxy");
        }

        return response;
    }
}
