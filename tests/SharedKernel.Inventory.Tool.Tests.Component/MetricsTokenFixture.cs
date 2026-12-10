using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>technitium metrics-token</c> commands against a fake server and rejects any transcript that discloses a secret.</summary>
internal sealed class MetricsTokenFixture : IDisposable
{
    /// <summary>The password that the operator generates for the dedicated user and then drops.</summary>
    internal const string GeneratedPassword = "fixture-generated-user-password";

    /// <summary>A synthetic declaration with every key present.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: http://dns-admin.example.test:5380
        admin:
          username: admin
          passwordRef: TECHNITIUM_TEST_PASSWORD
        metrics:
          user: metrics
          tokenName: scrape
        """;

    private readonly TemporaryDirectory directory = new();
    private readonly bool generatePassword;

    /// <summary>Creates a fixture whose output file is in a fresh directory.</summary>
    internal MetricsTokenFixture(bool generatePassword = false)
    {
        Output = Path.Join(directory.Path, "metrics.token");
        this.generatePassword = generatePassword;
    }

    /// <summary>Gets the fake server.</summary>
    internal FakeTechnitiumTokens Server { get; } = new();

    /// <summary>Gets the file that receives a minted token.</summary>
    internal string Output { get; }

    /// <summary>Gets the credential references that the operator read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Gets a path under the fixture directory, or an empty path for an empty name.</summary>
    internal string InDirectory(string name) => name.Length == 0 ? "" : Path.Join(directory.Path, name);

    /// <summary>Runs <c>mint</c> and returns the exit code and both streams.</summary>
    internal async Task<(int Exit, string Output, string Error)> Mint(string declaration = Declaration, string? password = FakeTechnitium.AdminPassword, string? output = null)
        => await Run(["mint", "--site", await Write(declaration), "--output", output ?? Output], password, null);

    /// <summary>Runs <c>mint</c> that stores the token in a key of the store's encrypted file, with the options that a site passes.</summary>
    internal async Task<(int Exit, string Output, string Error)> MintInto(CustodyStore store, params string[] destination)
        => await Run(["mint", "--site", await Write(Declaration), .. destination, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity], FakeTechnitium.AdminPassword, null, store);

    /// <summary>Runs <c>mint</c> with the arguments as given and no credentials options, as the commands of a bare run are.</summary>
    internal async Task<(int Exit, string Output, string Error)> MintWith(params string[] destination)
        => await Run(["mint", "--site", await Write(Declaration), .. destination], FakeTechnitium.AdminPassword, null);

    /// <summary>Runs <c>verify</c> for a token and returns the exit code and both streams.</summary>
    internal async Task<(int Exit, string Output, string Error)> Verify(string? token, string declaration = Declaration, string reference = "METRICS_TOKEN_TEST")
        => await Run(["verify", "--site", await Write(declaration), "--token-env", reference], FakeTechnitium.AdminPassword, token);

    /// <summary>Runs <c>verify</c> with the default token reference.</summary>
    internal async Task<(int Exit, string Output, string Error)> VerifyDefault()
        => await Run(["verify", "--site", await Write(Declaration)], FakeTechnitium.AdminPassword, null);

    /// <summary>Runs arbitrary arguments below <c>metrics-token</c> and returns the exit code and both streams.</summary>
    internal async Task<(int Exit, string Output, string Error)> Raw(params string[] arguments) => await Run(arguments, FakeTechnitium.AdminPassword, null);

    /// <summary>Removes the temporary files and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }

    private async Task<string> Write(string declaration)
    {
        var path = Path.Join(directory.Path, "private-metrics.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        return path;
    }

    private async Task<(int Exit, string Output, string Error)> Run(string[] arguments, string? password, string? token, CustodyStore? store = null)
    {
        var operation = new MetricsTokenOperator(() => Server.Transport, reference =>
        {
            Reads.Add(reference);
            return reference == "TECHNITIUM_TEST_PASSWORD" ? password : token;
        }, generatePassword ? null : () => GeneratedPassword);
        var root = new RootCommand { TechnitiumCommandLine.Create(null, operation) };
        if (store is not null)
        {
            new CustodyOptions().Attach(root, store.Tools);
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "metrics-token", .. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeTechnitium.AdminPassword, FakeTechnitium.Session, GeneratedPassword, "fixture-metrics-token", "private-metrics" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString(), error.ToString());
    }
}
