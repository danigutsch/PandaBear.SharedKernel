using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>opencloud</c> commands against a fake service and fake switch commands, and rejects any transcript that discloses a secret.</summary>
internal sealed class OpenCloudFixture : IDisposable
{
    /// <summary>A synthetic token declaration with every key present.</summary>
    internal const string Declaration = """
        version: 1
        server: https://cloud.example.test/
        admin:
          username: admin
          tokenRef: OC_ADMIN_TOKEN
        roster: [alice, bob]
        expiry: 24h
        impersonation:
          enable:
            - [switchctl, apply, "on"]
            - [switchctl, restart]
          disable:
            - [switchctl, apply, "off"]
            - [switchctl, restart]
        """;

    private static readonly string[] RevokedFlag = ["--revoked"];

    private readonly TemporaryDirectory directory = new();

    /// <summary>Creates a fixture whose files live in a fresh directory.</summary>
    internal OpenCloudFixture() => Switch = new(Server);

    /// <summary>Gets the fake service.</summary>
    internal FakeOpenCloud Server { get; } = new();

    /// <summary>Gets the fake switch commands.</summary>
    internal FakeSwitch Switch { get; }

    /// <summary>Gets or sets the token that environment references resolve to.</summary>
    internal Dictionary<string, string?> Environment { get; } = new(StringComparer.Ordinal) { ["OC_ADMIN_TOKEN"] = FakeOpenCloud.AdminToken };

    /// <summary>Gets the references that the commands read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Gets the directory that holds the fixture's files.</summary>
    internal string Directory => directory.Path;

    /// <summary>Gets the path of a file in the fixture directory.</summary>
    internal string InDirectory(string name) => Path.Join(directory.Path, name);

    /// <summary>Writes a file and returns its path.</summary>
    internal async Task<string> Write(string name, string content)
    {
        var path = InDirectory(name);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }

    /// <summary>Runs <c>token mint</c> for a user into an output file in the fixture directory.</summary>
    internal async Task<(int Exit, string Output, string Error)> Mint(string user, string output = "minted.token", string declaration = Declaration)
        => await Run("token", "mint", "--site", await Write("token.yml", declaration), "--user", user, "--output", InDirectory(output));

    /// <summary>Runs <c>token revoke</c> for a user.</summary>
    internal async Task<(int Exit, string Output, string Error)> Revoke(string user, string declaration = Declaration)
        => await Run("token", "revoke", "--site", await Write("token.yml", declaration), "--user", user);

    /// <summary>Runs <c>token verify</c> for a user and a token that the environment supplies.</summary>
    internal async Task<(int Exit, string Output, string Error)> Verify(string user, string? token, bool revoked = false, string reference = "OC_PROOF_TOKEN")
    {
        Environment["OC_PROOF_TOKEN"] = token;
        return await Run(["token", "verify", "--site", await Write("token.yml", Declaration), "--user", user, "--token-env", reference, .. revoked ? RevokedFlag : []]);
    }

    /// <summary>Asserts that minting with this declaration is refused as invalid before any credential, command or request is used.</summary>
    internal async Task ShouldRefuse(string declaration)
    {
        var result = await Mint("alice", declaration: declaration);

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("Invalid OpenCloud token declaration", StringComparison.Ordinal);
        Reads.ShouldBeEmpty();
        Switch.Steps.ShouldBeEmpty();
        Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Runs a command below <c>opencloud</c>, with the usual transcript check.</summary>
    internal async Task<(int Exit, string Output, string Error)> Run(params string[] arguments)
    {
        var host = new OpenCloudHost(() => Server, reference =>
        {
            Reads.Add(reference);
            return Environment.GetValueOrDefault(reference);
        }, Switch, Switch);
        var root = new RootCommand { OpenCloudCommandLine.Create(host) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["opencloud", .. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeOpenCloud.AdminToken, FakeOpenCloud.AdminPassword, "private output", "private error", "private transport" }.Concat(Server.Credentials))
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Removes the temporary files and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
