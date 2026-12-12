using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>forgejo smoke</c> against an in-memory Forgejo and an in-memory identity provider, and rejects any transcript that discloses a credential.</summary>
internal sealed class ForgejoSmokeFixture : IDisposable
{
    /// <summary>The break-glass password.</summary>
    internal const string AdminPassword = "forge-admin-secret-value";

    /// <summary>The OIDC client secret.</summary>
    internal const string ClientSecret = "client-secret-value";

    /// <summary>The synthetic declaration.</summary>
    internal const string Declaration = """
        version: 1
        server: https://forge.test
        metricsRequireBearer: true
        oidc:
          provider: https://auth.test
          slug: forge
          source: idp
          clientId: forge-client
          secretRef: SSO_SECRET_REF
        breakGlass:
          user: forge-admin
          passwordRef: ADMIN_REF
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes a forge and a provider that match <see cref="Declaration"/>.</summary>
    internal ForgejoSmokeFixture()
    {
        Forge.AddUser("forge-admin", AdminPassword);
        Provider.AddClient("forge-client", ClientSecret, "https://forge.test/user/oauth2/idp/callback");
        Secrets["ADMIN_REF"] = AdminPassword;
        Secrets["SSO_SECRET_REF"] = ClientSecret;
    }

    /// <summary>Gets the forge.</summary>
    internal FakeForgejoSignIn Forge { get; } = new();

    /// <summary>Gets the identity provider.</summary>
    internal FakeAuthentikSignIn Provider { get; } = new();

    /// <summary>Gets the environment that supplies the credentials.</summary>
    internal Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the metrics store that the declared store proofs ask.</summary>
    internal FakeStoreProofStore Store { get; } = new();

    /// <summary>Gets or sets a value indicating whether the metrics store does not answer until the request is cancelled.</summary>
    internal bool StoreHang { get; set; }

    /// <summary>Gets or sets a value indicating whether no server answers until the request is cancelled.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets or sets a value indicating whether the tool reads its credentials through the site custody instead of <see cref="Secrets"/>.</summary>
    internal bool ThroughCustody { get; set; }

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The per-request deadline argument.</param>
    /// <param name="real">Uses the real transport and the real environment instead of the in-memory ones.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    internal async Task<(int ExitCode, string Output)> Run(string declaration = Declaration, string timeout = "5", bool real = false, bool missing = false)
    {
        var path = Path.Join(directory.Path, "private-forgejo-smoke.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { ForgejoCommandLine.Create(smoke: real ? new ForgejoSmokeOperator() : new ForgejoSmokeOperator(Open, ThroughCustody ? null : Secret)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["forgejo", "smoke", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeStoreProofStore.Bearer, AdminPassword, ClientSecret, "wrong-secret", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("forge-admin:" + AdminPassword)) })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        transcript.ShouldNotContain("private-forgejo-smoke", StringComparison.Ordinal);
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

                return request.RequestUri!.Host == "forge.test" ? Forge.Handle(request) : Provider.Handle(request);
            });
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
