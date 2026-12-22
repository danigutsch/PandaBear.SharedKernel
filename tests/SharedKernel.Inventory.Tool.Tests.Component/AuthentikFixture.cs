using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal Authentik commands against an in-memory instance and returns results that name what no transcript may disclose: the token or a raw secret.</summary>
internal sealed class AuthentikFixture : IDisposable
{
    /// <summary>Synthetic declaration for both commands.</summary>
    public const string Declaration = """
        version: 1
        server: https://auth.test
        operator:
          account: operator-example
          tokenRef: AK_TOKEN_REF
        audit:
          declared:
            group:
              - ops-team
            application:
              - wiki
            provider:
              - wiki-provider
            outpost:
              - authentik.io/outposts/embedded
          liveOnly:
            - kind: brand
              identity: console.test
              reason: made in the console before blueprints existed
        blueprints:
          pathPrefix: custom/
          instances:
            - custom/groups.yaml
            - custom/apps.yaml
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the instance that answers the tool.</summary>
    public FakeAuthentik Server { get; } = new();

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    public int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    public int Transports { get; private set; }

    /// <summary>Gets a path inside the private temporary directory.</summary>
    public string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Runs one command and returns its exit code and complete transcript.</summary>
    public async Task<ScreenedRun> Run(string group, string verb, string declaration = Declaration, string? token = FakeAuthentik.Token,
        string[]? extra = null, bool declared = true)
    {
        var run = await RunStreams(group, verb, declaration, token, extra, declared);
        return run.Merged();
    }

    /// <summary>Runs one command and returns its exit code, standard output and standard error apart; the result carries the secrecy check.</summary>
    public async Task<ScreenedRun> RunStreams(string group, string verb, string declaration = Declaration, string? token = FakeAuthentik.Token,
        string[]? extra = null, bool declared = true)
    {
        var path = PathOf("private-authentik.yml");
        if (declared)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { AuthentikCommandLine.Create(new AuthentikAuditOperator(Open, Secret), new AuthentikBlueprintOperator(Open, Secret)) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["authentik", group, verb, "--site", path, .. extra ?? []]));
        var screening = new Screening([run.Output + run.Error], [FakeAuthentik.Token, "wrong-token", "private-authentik", FakeAuthentik.ClientSecret, FakeAuthentik.Context]);
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, screening);

        string? Secret(string reference)
        {
            SecretReads++;
            return reference == "AK_TOKEN_REF" ? token : null;
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler(Server.Handle);
        }
    }

    /// <summary>Runs <c>audit verify</c> while the invocation is canceled by the first request, and returns the exit code and complete transcript.</summary>
    public async Task<(int ExitCode, string Output)> RunCanceled()
    {
        await File.WriteAllTextAsync(PathOf("private-authentik.yml"), Declaration, TestContext.Current.CancellationToken);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Server.Before = source.Cancel;
        var root = new RootCommand { AuthentikCommandLine.Create(new AuthentikAuditOperator(() => new DelegateHttpMessageHandler(Server.Handle), static _ => FakeAuthentik.Token)) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["authentik", "audit", "verify", "--site", PathOf("private-authentik.yml")]), source.Token);
        return (run.ExitCode, run.Output + run.Error);
    }

    /// <summary>Runs <c>audit verify</c> through the real defaults, which read the environment and open a real transport.</summary>
    public static async Task<(int ExitCode, string Output)> RunDefault(string declarationPath)
    {
        var root = new RootCommand { AuthentikCommandLine.Create() };
        var run = await InventoryCommandHarness.Capture(root.Parse(["authentik", "audit", "verify", "--site", declarationPath]));
        return (run.ExitCode, run.Output + run.Error);
    }

    /// <summary>Removes the temporary declaration and exports.</summary>
    public void Dispose() => directory.Dispose();
}
