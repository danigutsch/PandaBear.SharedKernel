using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal Forgejo commands against an in-memory instance and returns results that name what no transcript may disclose: the token.</summary>
internal sealed class ForgejoFixture : IDisposable
{
    /// <summary>Synthetic declaration for both commands.</summary>
    public const string Declaration = """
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
    public FakeForgejo Forge { get; } = new();

    /// <summary>Gets the environment variables other than the token that the tool can read, such as the markers of a CI job.</summary>
    public Dictionary<string, string> Environment { get; } = [];

    /// <summary>Gets or sets the name of the machine that the tool believes it runs on, or <see langword="null"/> to use the real one.</summary>
    public string? HostName { get; set; } = "operator-laptop";

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    public int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    public int Transports { get; private set; }

    /// <summary>Runs one command and returns its exit code and complete transcript, which carries the secrecy check.</summary>
    public async Task<ScreenedRun> Run(string group, string verb, string declaration = Declaration, string? token = FakeForgejo.Token, bool bom = false, string[]? arguments = null, string? delegateToken = FakeForgejo.DelegateToken)
    {
        var run = await RunStreams(group, verb, declaration, token, bom, arguments, delegateToken);
        return run.Merged();
    }

    /// <summary>Runs one command and returns its exit code, standard output and standard error apart; the result carries the secrecy check.</summary>
    public async Task<ScreenedRun> RunStreams(string group, string verb, string declaration = Declaration, string? token = FakeForgejo.Token, bool bom = false, string[]? arguments = null, string? delegateToken = FakeForgejo.DelegateToken)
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
        var run = await InventoryCommandHarness.Capture(root.Parse(["forgejo", group, verb, "--site", path, .. arguments ?? []]));
        var screening = new Screening([run.Output + run.Error], [FakeForgejo.Token, "wrong-token", "private-forge", "registration-token-", "temporary-user-token-"]);
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, screening);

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
