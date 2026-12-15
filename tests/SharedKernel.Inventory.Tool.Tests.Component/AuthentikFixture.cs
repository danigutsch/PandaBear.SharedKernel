using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal Authentik commands against an in-memory instance and rejects any transcript that discloses the token or a raw secret.</summary>
internal sealed class AuthentikFixture : IDisposable
{
    /// <summary>Synthetic declaration for both commands.</summary>
    internal const string Declaration = """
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
    internal FakeAuthentik Server { get; } = new();

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Gets a path inside the private temporary directory.</summary>
    internal string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Runs one command and returns its exit code and complete transcript, which is checked for secrets.</summary>
    internal async Task<(int ExitCode, string Output)> Run(string group, string verb, string declaration = Declaration, string? token = FakeAuthentik.Token,
        string[]? extra = null, bool declared = true)
    {
        var (exitCode, output, error) = await RunStreams(group, verb, declaration, token, extra, declared);
        return (exitCode, output + error);
    }

    /// <summary>Runs one command and returns its exit code, standard output and standard error apart; the transcript is checked for secrets.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> RunStreams(string group, string verb, string declaration = Declaration, string? token = FakeAuthentik.Token,
        string[]? extra = null, bool declared = true)
    {
        var path = PathOf("private-authentik.yml");
        if (declared)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { AuthentikCommandLine.Create(new AuthentikAuditOperator(Open, Secret), new AuthentikBlueprintOperator(Open, Secret)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["authentik", group, verb, "--site", path, .. extra ?? []]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain(FakeAuthentik.Token, StringComparison.Ordinal);
        transcript.ShouldNotContain("wrong-token", StringComparison.Ordinal);
        transcript.ShouldNotContain("private-authentik", StringComparison.Ordinal);
        transcript.ShouldNotContain(FakeAuthentik.ClientSecret, StringComparison.Ordinal);
        transcript.ShouldNotContain(FakeAuthentik.Context, StringComparison.Ordinal);
        return (result, output.ToString(), error.ToString());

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
    internal async Task<(int ExitCode, string Output)> RunCanceled()
    {
        await File.WriteAllTextAsync(PathOf("private-authentik.yml"), Declaration, TestContext.Current.CancellationToken);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Server.Before = source.Cancel;
        var root = new RootCommand { AuthentikCommandLine.Create(new AuthentikAuditOperator(() => new DelegateHttpMessageHandler(Server.Handle), static _ => FakeAuthentik.Token)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["authentik", "audit", "verify", "--site", PathOf("private-authentik.yml")]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, source.Token);
        return (result, output.ToString() + error);
    }

    /// <summary>Runs <c>audit verify</c> through the real defaults, which read the environment and open a real transport.</summary>
    internal static async Task<(int ExitCode, string Output)> RunDefault(string declarationPath)
    {
        var root = new RootCommand { AuthentikCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["authentik", "audit", "verify", "--site", declarationPath]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (result, output.ToString() + error);
    }

    /// <summary>Removes the temporary declaration and exports.</summary>
    public void Dispose() => directory.Dispose();
}
