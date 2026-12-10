using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>technitium admin-password</c> commands against a fake server and rejects any transcript that discloses a password.</summary>
internal sealed class AdminPasswordFixture : IDisposable
{
    /// <summary>The value the declaration wants the server to hold.</summary>
    internal const string Desired = "fixture-desired-secret";

    /// <summary>The value the server held before the rotation.</summary>
    internal const string Old = "fixture-old-secret";

    /// <summary>A value that an earlier, interrupted rotation may have left on the server.</summary>
    internal const string Older = "fixture-older-secret";

    /// <summary>A synthetic declaration naming the desired and two previous references.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: http://dns-admin.example.test:5380
        admin:
          username: admin
          passwordRef: TECHNITIUM_NEW_PASSWORD
        previous: [TECHNITIUM_OLD_PASSWORD, TECHNITIUM_OLDER_PASSWORD]
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Creates a fixture whose server holds <paramref name="live"/>.</summary>
    internal AdminPasswordFixture(string live) => Server = new(live);

    /// <summary>Gets the fake server.</summary>
    internal FakeTechnitiumPassword Server { get; }

    /// <summary>Gets the references the operator read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Gets the values the environment holds, keyed by reference.</summary>
    internal Dictionary<string, string?> Environment { get; } = new(StringComparer.Ordinal)
    {
        ["TECHNITIUM_NEW_PASSWORD"] = Desired,
        ["TECHNITIUM_OLD_PASSWORD"] = Old,
        ["TECHNITIUM_OLDER_PASSWORD"] = Older
    };

    /// <summary>Runs one command and returns the exit code and both streams.</summary>
    internal async Task<(int Exit, string Output, string Error)> Run(string verb, string declaration = Declaration)
    {
        var path = Path.Join(directory.Path, "private-password.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new AdminPasswordOperator(() => Server.Transport, reference =>
        {
            Reads.Add(reference);
            return Environment.GetValueOrDefault(reference);
        });
        var root = new RootCommand { TechnitiumCommandLine.Create(null, null, null, operation) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "admin-password", verb, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error + string.Join('\n', Server.Requests.Select(request => request.Url));
        foreach (var secret in new[] { Desired, Old, Older, "private-password", "private native text", "fixture-session" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString(), error.ToString());
    }

    private async Task<(int Exit, string Output, string Error)> Raw(string[] arguments)
    {
        var operation = new AdminPasswordOperator(() => Server.Transport, reference => Environment.GetValueOrDefault(reference));
        var root = new RootCommand { TechnitiumCommandLine.Create(null, null, null, operation) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "admin-password", .. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Returns the help text of one command.</summary>
    internal async Task<string> Help(string verb) => (await Raw([verb, "--help"])).Output;

    /// <summary>Runs one command without its site option.</summary>
    internal async Task<(int Exit, string Output, string Error)> Missing(string verb) => await Raw([verb]);

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
