using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>radicale smoke</c> against an in-memory Radicale and rejects any transcript that discloses a credential.</summary>
internal sealed class RadicaleSmokeFixture : IDisposable
{
    /// <summary>The synthetic declaration.</summary>
    internal const string Declaration = """
        version: 1
        origin: https://cal.example.test
        shared: shared/family
        link: family
        canary: restore-canary.ics
        collections:
          - appointments
        accounts:
          - user: bob
            passwordRef: BOB_REF
          - user: alice
            passwordRef: ALICE_REF
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes a Radicale with the two declared accounts.</summary>
    internal RadicaleSmokeFixture()
    {
        Server.AddAccount("alice", "alice-fixture-word");
        Server.AddAccount("bob", "bob-fixture-word");
        Secrets["ALICE_REF"] = "alice-fixture-word";
        Secrets["BOB_REF"] = "bob-fixture-word";
    }

    /// <summary>Gets the server.</summary>
    internal FakeRadicale Server { get; } = new();

    /// <summary>Gets the environment that supplies the passwords.</summary>
    internal Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The per-request deadline argument.</param>
    /// <param name="real">Uses the real transport and environment, which the caller must make harmless.</param>
    internal async Task<(int ExitCode, string Output)> Run(string declaration = Declaration, string timeout = "5", bool real = false)
    {
        var path = Path.Join(directory.Path, "private-radicale-smoke.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { RadicaleCommandLine.Create(real ? new RadicaleSmokeOperator() : new RadicaleSmokeOperator(Open, Secret)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["radicale", "smoke", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { "alice-fixture-word", "bob-fixture-word", "private-radicale-smoke" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (result, transcript);

        string? Secret(string reference)
        {
            SecretReads++;
            return Secrets.GetValueOrDefault(reference);
        }

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler((request, _) => Task.FromResult(Server.Handle(request)));
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
