using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal <c>technitium adblock</c> commands against a stateful fake server and rejects any transcript that discloses a secret.</summary>
internal sealed class AdblockFixture : IDisposable
{
    /// <summary>A synthetic enforce declaration with every key present.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: http://dns-admin.example.test:5380
        admin:
          username: admin
          passwordRef: TECHNITIUM_TEST_PASSWORD
        mode: enforce
        blocking:
          enabled: true
          type: AnyAddress
          blocklistUrls:
            - https://lists.example.test/ads.txt?key=private-list-key
          bypass: [192.0.2.99]
          allow: [media.example.test, shop.example.test]
          block: [tracker.example.test]
          probe: ads.example.test
        prerequisites:
          - Review the verify output
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the fake server.</summary>
    internal FakeTechnitiumBlocking Server { get; } = new();

    /// <summary>Gets the pauses the operator asked for between block-list polls.</summary>
    internal List<TimeSpan> Delays { get; } = [];

    /// <summary>Gets the credential references that the operator read.</summary>
    internal List<string> Reads { get; } = [];

    /// <summary>Puts the server in the state that <see cref="Declaration"/> declares, with a loaded list.</summary>
    internal void Converge()
    {
        Server.Enabled = true;
        Server.Type = "AnyAddress";
        Server.Urls.Add("https://lists.example.test/ads.txt?key=private-list-key");
        Server.Bypass.Add("192.0.2.99");
        Server.Allowed.UnionWith(["media.example.test", "shop.example.test"]);
        Server.Blocked.Add("tracker.example.test");
        Server.Listed.UnionWith(["ads.example.test", "shop.example.test"]);
        Server.Loaded();
    }

    /// <summary>Introduces one kind of drift into a converged server.</summary>
    internal void Break(string kind)
    {
        switch (kind)
        {
            case "blocking_disabled_live":
                Server.Enabled = false;
                break;
            case "missing_blocklist_urls":
                Server.Urls.Clear();
                break;
            case "unexpected_blocklist_urls":
                Server.Urls.Add("https://rogue.example.test/list.txt");
                break;
            case "unexpected_blocking_bypass_entries":
                Server.Bypass.Add("192.0.2.200");
                break;
            case "missing_blocking_bypass_entries":
                Server.Bypass.Clear();
                break;
            case "blocking_type_mismatch":
                Server.Type = "NxDomain";
                break;
            case "missing_allow_fqdns":
                Server.Allowed.Remove("media.example.test");
                break;
            case "missing_block_fqdns":
                Server.Blocked.Clear();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    /// <summary>Runs one command and returns the exit code, parsed report and both streams.</summary>
    internal async Task<(int Exit, JsonObject? Report, string Error)> Run(string verb, string declaration = Declaration, string? password = FakeTechnitium.AdminPassword)
    {
        var path = Path.Join(directory.Path, "private-adblock.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var operation = new AdblockOperator(() => Server.Transport, reference =>
        {
            Reads.Add(reference);
            return password;
        }, (interval, _) =>
        {
            Delays.Add(interval);
            return Task.CompletedTask;
        });
        var root = new RootCommand { TechnitiumCommandLine.Create(operation) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "adblock", verb, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeTechnitium.AdminPassword, FakeTechnitium.Session, "private-list-key", "private-adblock" })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (exit, output.ToString().Length == 0 ? null : JsonNode.Parse(output.ToString())!.AsObject(), error.ToString());
    }

    /// <summary>Runs a command whose declaration file does not exist.</summary>
    internal async Task<(int Exit, string Error)> RunMissing(string verb)
    {
        var root = new RootCommand { TechnitiumCommandLine.Create(new AdblockOperator(() => Server.Transport, _ => FakeTechnitium.AdminPassword)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["technitium", "adblock", verb, "--site", Path.Join(directory.Path, "absent.yml")]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exit, error.ToString());
    }

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Server.Dispose();
    }
}
