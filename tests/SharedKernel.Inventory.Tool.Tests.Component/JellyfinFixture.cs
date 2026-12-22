using System.CommandLine;
using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the <c>jellyfin</c> commands against an in-memory server and rejects any transcript that discloses a password or a token, and any read verb that writes.</summary>
internal sealed class JellyfinFixture : IDisposable
{
    /// <summary>The administrator's password.</summary>
    public const string AdminPassword = "admin-secret-value";
    /// <summary>The previous generation of the administrator's password.</summary>
    public const string PreviousPassword = "previous-secret-value";
    /// <summary>The first account's password.</summary>
    public const string AlicePassword = "alice-secret-value";
    /// <summary>The second account's password.</summary>
    public const string BobPassword = "bob-secret-value";

    /// <summary>A complete synthetic declaration.</summary>
    public const string Declaration = """
        version: 1
        endpoint: https://media.example.test
        deviceId: fixture-device
        administrator:
          name: keeper
          passwordRef: ADMIN_REF
          previousPasswordRef: PREVIOUS_REF
        wizard:
          serverName: fixture-lab
          uiCulture: en-US
          metadataCountryCode: DE
          preferredMetadataLanguage: en
          enableRemoteAccess: true
          enableAutomaticPortMapping: false
        network:
          knownProxies: [192.0.2.10]
          localNetworkSubnets: [192.0.2.0/24, 100.64.0.0/10]
          enableRemoteAccess: true
          enableUpnp: false
          autoDiscovery: false
        encoding:
          enableThrottling: true
          enableSegmentDeletion: true
          hardwareDecodingCodecs: [h264, hevc]
        users:
          lockout: 5
          disableUnlisted: true
          accounts:
            - name: alice
              passwordRef: ALICE_REF
            - name: bob
              passwordRef: BOB_REF
        libraries:
          - name: Films
            collectionType: movies
            path: /media/Films
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes the secrets and an empty, unconfigured server.</summary>
    public JellyfinFixture()
    {
        Secrets["ADMIN_REF"] = AdminPassword;
        Secrets["PREVIOUS_REF"] = PreviousPassword;
        Secrets["ALICE_REF"] = AlicePassword;
        Secrets["BOB_REF"] = BobPassword;
    }

    /// <summary>Gets the server.</summary>
    public FakeJellyfin Server { get; } = new();

    /// <summary>Gets the environment that supplies the passwords.</summary>
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    public int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    public int Transports { get; private set; }

    /// <summary>Gets or sets a status that every response gets instead of the fake's answer, or <see langword="null"/>.</summary>
    public HttpStatusCode? Redirect { get; set; }

    /// <summary>Makes the server look exactly as <see cref="Declaration"/> declares it, set up by the declared administrator.</summary>
    public void Converge()
    {
        var admin = Server.Finish("keeper", AdminPassword);
        Server.Network["KnownProxies"] = new JsonArray("192.0.2.10");
        Server.Network["LocalNetworkSubnets"] = new JsonArray("100.64.0.0/10", "192.0.2.0/24");
        Server.Network["EnableRemoteAccess"] = true;
        Server.Network["EnableUPnP"] = false;
        Server.Network["AutoDiscovery"] = false;
        Server.EncodingDocument["EnableThrottling"] = true;
        Server.EncodingDocument["EnableSegmentDeletion"] = true;
        Server.EncodingDocument["HardwareDecodingCodecs"] = new JsonArray("hevc", "h264");
        Server.Add("alice", AlicePassword);
        Server.Add("bob", BobPassword);
        Server.AddLibrary("Films", "movies", "/media/Films");
        admin.Policy["LoginAttemptsBeforeLockout"] = -1;
        Server.Requests.Clear();
    }

    /// <summary>Creates a fixture whose server is already set up as <see cref="Declaration"/> declares it.</summary>
    public static JellyfinFixture Converged()
    {
        var fixture = new JellyfinFixture();
        fixture.Converge();
        return fixture;
    }

    /// <summary>Runs one verb and returns its exit code and complete transcript.</summary>
    public async Task<(int ExitCode, string Output)> Run(string verb, string declaration = Declaration)
    {
        var writesBefore = Server.Writes.Count();
        var path = Path.Join(directory.Path, "private-jellyfin.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { JellyfinCommandLine.Create(new JellyfinOperator(Open, Secret)) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["jellyfin", verb, "--site", path]));
        var transcript = run.Output + run.Error;
        foreach (var secret in new[] { AdminPassword, PreviousPassword, AlicePassword, BobPassword, "fixture-token", "wrong-secret", "private-jellyfin" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        if (verb != "apply")
        {
            Server.Writes.Count().ShouldBe(writesBefore);
        }

        return (run.ExitCode, transcript);

        string? Secret(string reference)
        {
            SecretReads++;
            return Secrets.GetValueOrDefault(reference);
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler(async (request, ct) => Redirect is { } status
                ? new HttpResponseMessage(status) { Headers = { Location = new Uri("https://elsewhere.example.test/") } }
                : await Server.Handle(request, ct));
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
