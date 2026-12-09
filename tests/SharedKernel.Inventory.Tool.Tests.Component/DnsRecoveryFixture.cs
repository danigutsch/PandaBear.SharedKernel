using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>dns-records recovery</c> commands against a fake secondary server and rejects any transcript that discloses a secret.</summary>
internal sealed class DnsRecoveryFixture : IDisposable
{
    /// <summary>The comment that marks an override as the recovery's own.</summary>
    internal const string Owner = "recovery-test-v1";

    /// <summary>A synthetic declaration with two services.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: https://dns2.example.test:5443
        admin:
          username: admin
          passwordRef: RECOVERY_TEST_PASSWORD
        ttl: 30
        owner: recovery-test-v1
        targets:
          standby: 192.0.2.33
          primary: 192.0.2.34
        names:
          vault: vault.example.test
          auth: auth.example.test
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the fake server.</summary>
    internal FakeTechnitiumRecovery Server { get; } = new();

    /// <summary>Gets the credential references that the operator read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Runs one command and returns the exit code, parsed report and both streams.</summary>
    /// <param name="verb">The verb.</param>
    /// <param name="service">The service key.</param>
    /// <param name="target">The target key, or <see langword="null"/> for <c>standby</c>.</param>
    /// <param name="ack">Whether <c>--ack</c> is passed.</param>
    /// <param name="declaration">The declaration text.</param>
    /// <param name="password">The credential the environment holds.</param>
    /// <param name="omitTarget">Whether <c>--target</c> is left out altogether.</param>
    internal async Task<(int Exit, JsonObject? Report, string Error)> Run(string verb, string service = "vault", string? target = null, bool ack = false,
        string declaration = Declaration, string? password = FakeTechnitium.AdminPassword, bool omitTarget = false)
    {
        var path = Path.Join(directory.Path, "private-recovery.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new DnsRecoveryOperator(() => Server.Transport, reference =>
        {
            Reads.Add(reference);
            return password;
        });
        var root = new RootCommand { DnsRecordCommandLine.Create(null, operation) };
        List<string> args = ["dns-records", "recovery", verb, "--site", path, "--service", service];
        if (!omitTarget)
        {
            args.AddRange(["--target", target ?? "standby"]);
        }

        if (ack)
        {
            args.Add("--ack");
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse([.. args]).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeTechnitium.AdminPassword, FakeTechnitium.Session, "private-recovery" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        var text = output.ToString();
        var isReport = text.Length > 0 && text[0] == '{';
        return (exit, isReport ? JsonNode.Parse(text)!.AsObject() : null, isReport ? error.ToString() : text + error);
    }

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
