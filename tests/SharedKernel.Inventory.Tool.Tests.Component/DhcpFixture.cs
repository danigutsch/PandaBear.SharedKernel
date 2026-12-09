using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>technitium dhcp</c> commands against a stateful fake server and rejects any transcript that discloses a secret.</summary>
internal sealed class DhcpFixture : IDisposable
{
    /// <summary>A synthetic declaration past the cutover gate, with two reservations.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: http://dns-admin.example.test:5380
        admin:
          username: admin
          passwordRef: TECHNITIUM_TEST_PASSWORD
        cutover: true
        listener:
          hostNetwork: true
          publishedUdp67: false
        scope:
          name: lan
          startingAddress: 192.0.2.100
          endingAddress: 192.0.2.199
          subnetMask: 255.255.255.0
          routerAddress: 192.0.2.1
          domainName: lan.example.test
          dnsServers: [192.0.2.53, 192.0.2.54]
          leaseTimeDays: 2
          reservations:
            - {mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}
            - {mac: "00:11:22:33:44:58", ip: 192.0.2.11}
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the fake server.</summary>
    internal FakeTechnitiumDhcp Server { get; } = new();

    /// <summary>Gets the credential references that the operator read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Runs one command and returns the exit code, parsed report and both streams.</summary>
    internal async Task<(int Exit, JsonObject? Report, string Error)> Run(string verb, string declaration = Declaration, string? password = FakeTechnitium.AdminPassword)
    {
        var path = Path.Join(directory.Path, "private-dhcp.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new DhcpOperator(() => Server.Transport, reference =>
        {
            Reads.Add(reference);
            return password;
        });
        var root = new RootCommand { TechnitiumCommandLine.Create(null, null, operation) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "dhcp", verb, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeTechnitium.AdminPassword, FakeTechnitium.Session, "private-dhcp" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString().Length == 0 ? null : JsonNode.Parse(output.ToString())!.AsObject(), error.ToString());
    }

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
