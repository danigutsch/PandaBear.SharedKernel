using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the review boundary for the service deployment CLI.</summary>
public sealed class ServiceCommandTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task Each_service_command_requires_the_approved_artifact_and_guest(string verb)
    {
        // Act
        var help = await Invoke("services", verb, "--help");

        // Assert
        help.ExitCode.ShouldBe(0);
        help.Output.ShouldContain("--compose-file", StringComparison.Ordinal);
        help.Output.ShouldContain("--sha256", StringComparison.Ordinal);
        help.Output.ShouldContain("--host", StringComparison.Ordinal);
        help.Output.ShouldContain("--site", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_site_fails_before_requesting_a_login_or_secret()
    {
        // Arrange
        using var root = new TemporaryDirectory();

        // Act
        var result = await Invoke("services", "plan", "--host", "guest", "--site", Path.Join(root.Path, "missing.yaml"), "--compose-file", "compose.yaml", "--sha256", new string('0', 64));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("plan", "matched", 0, 2)]
    [InlineData("verify", "matched", 1, 2)]
    [InlineData("apply", "matched", 2, 2)]
    [InlineData("plan", "bad-digest", 2, 0)]
    [InlineData("plan", "failed-read", 2, 1)]
    public async Task Invokes_the_pinned_transport_only_after_accepting_the_approved_bytes(string verb, string scenario, int exitCode, int calls)
    {
        // Arrange
        using var site = new HostCommandFixture();
        const string declaration = """

            recipientGroups:
              - id: operators
                shared: true
                owners: []
                admins: [age1s6ljywnmxkxndew9qztcjgfa3lsqfwe0rec66a9jjugzuxaagg3sgumkyf, age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h]
            secrets: [{path: shared.sops.yaml, recipientGroup: operators}]
            services:
              - {id: store, type: postgres, host: guest, storageRoot: /srv/test/database, databaseName: repos, passwordParameter: db-pass, passwordSecret: 'shared.sops.yaml#db'}
            """;
        var compose = ServiceArtifactFixture.Compose;
        var storeOnly = compose[..compose.IndexOf("  forge:", StringComparison.Ordinal)] + compose[compose.LastIndexOf("\nnetworks:", StringComparison.Ordinal)..];
        var bytes = Encoding.UTF8.GetBytes(storeOnly);
        var digest = scenario == "bad-digest" ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(bytes));
        var token = TestContext.Current.CancellationToken;
        await File.AppendAllTextAsync(Path.Join(site.Root, "site.yaml"), "\n" + declaration, token);
        await File.WriteAllBytesAsync(Path.Join(site.Root, "compose.yaml"), bytes, token);
        File.Copy(Path.Join(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "shared.sops.yaml"), Path.Join(site.Root, "shared.sops.yaml"));
        var controller = ScriptedProcessRunner.InOrder(new ProcessOutput(scenario == "failed-read" ? 1 : 0, "-\n-"), new ProcessOutput(0, ""));
        string[] identity = verb == "apply" ? ["--age-identity", "invalid-relative-identity"] : [];

        // Act
        var result = await site.InvokeServices(controller, verb, ["--compose-file", "compose.yaml", "--sha256", digest, .. identity]);

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.Error);
        controller.Runs.Count.ShouldBe(calls, result.Error);
        if (calls == 2)
        {
            result.Output.ShouldContain("start service store", StringComparison.Ordinal);
        }
    }
}
