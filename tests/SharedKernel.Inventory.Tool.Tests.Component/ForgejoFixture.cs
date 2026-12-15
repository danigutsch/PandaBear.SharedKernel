using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal Forgejo commands against an in-memory instance and rejects any transcript that discloses the token.</summary>
internal sealed class ForgejoFixture : IDisposable
{
    /// <summary>Synthetic declaration for both commands.</summary>
    internal const string Declaration = """
        version: 1
        server: https://forge.test
        operator:
          account: operator-example
          tokenRef: FORGE_TOKEN_REF
        delegate:
          account: delegate-example
          tokenRef: FORGE_DELEGATE_REF
        protection:
          repos:
            - repo: acme/widgets
              statusChecks:
                - "ci / build (pull_request)"
              requiredApprovals: 1
          unprotected:
            - repo: acme/scratch
              reason: scratch space with no merge gate
        access:
          organization: acme
          admins:
            - alice
            - bob
            - carol
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the instance that answers the tool.</summary>
    internal FakeForgejo Forge { get; } = new();

    /// <summary>Gets the environment variables other than the token that the tool can read, such as the markers of a CI job.</summary>
    internal Dictionary<string, string> Environment { get; } = [];

    /// <summary>Gets or sets the name of the machine that the tool believes it runs on, or <see langword="null"/> to use the real one.</summary>
    internal string? HostName { get; set; } = "operator-laptop";

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Runs one command and returns its exit code and complete transcript.</summary>
    internal async Task<(int ExitCode, string Output)> Run(string group, string verb, string declaration = Declaration, string? token = FakeForgejo.Token, bool bom = false, string[]? arguments = null, string? delegateToken = FakeForgejo.DelegateToken)
    {
        var (exitCode, output, error) = await RunStreams(group, verb, declaration, token, bom, arguments, delegateToken);
        return (exitCode, output + error);
    }

    /// <summary>Runs one command and returns its exit code, standard output and standard error apart; the transcript is checked for secrets.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> RunStreams(string group, string verb, string declaration = Declaration, string? token = FakeForgejo.Token, bool bom = false, string[]? arguments = null, string? delegateToken = FakeForgejo.DelegateToken)
    {
        var path = Path.Join(directory.Path, "private-forge.yml");
        await File.WriteAllBytesAsync(path, [.. (bom ? System.Text.Encoding.UTF8.Preamble.ToArray() : []), .. System.Text.Encoding.UTF8.GetBytes(declaration)], TestContext.Current.CancellationToken);
        var root = new RootCommand
        {
            ForgejoCommandLine.Create(
                new ForgejoProtectionOperator(Open, Secret),
                new ForgejoAccessOperator(Open, Secret),
                new ForgejoAuditOperator(Open, Secret),
                runners: new ForgejoRunnersOperator(Open, Secret, HostName is null ? null : () => HostName))
        };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["forgejo", group, verb, "--site", path, .. arguments ?? []]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain(FakeForgejo.Token, StringComparison.Ordinal);
        transcript.ShouldNotContain("wrong-token", StringComparison.Ordinal);
        transcript.ShouldNotContain("private-forge", StringComparison.Ordinal);
        transcript.ShouldNotContain("registration-token-", StringComparison.Ordinal);
        transcript.ShouldNotContain("temporary-user-token-", StringComparison.Ordinal);
        return (result, output.ToString(), error.ToString());

        string? Secret(string reference)
        {
            SecretReads++;
            return reference switch { "FORGE_TOKEN_REF" => token, "FORGE_DELEGATE_REF" => delegateToken, _ => Environment.GetValueOrDefault(reference) };
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler(Forge.Handle);
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
