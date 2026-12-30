using System.Net;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows host with the WSL distribution <c>Example</c> and one declared rule.</summary>
internal sealed class HyperVScenario : IHyperVFirewall
{
    /// <summary>The program that prints the addresses.</summary>
    public const string AddressProgram = @"C:\Example\overlay.exe";

    private static readonly Guid Creator = new("aaaaaaaa-1111-2222-3333-444444444444");

    /// <summary>Creates a host without a rule.</summary>
    public HyperVScenario()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
    }

    /// <summary>Gets the declared rule.</summary>
    public static HyperVFirewallRule Rule { get; } = new("example-web", "Example web", "TCP", "8443", ["Old example web"]);

    /// <summary>Gets the declaration.</summary>
    public static HyperVFirewallDeclaration Declaration { get; } = new(Creator, ["198.51.100.0/24", "2001:db8:1::/48"], [Rule], [AddressProgram, "addresses"]);

    /// <summary>Gets the rule as Windows stores it for the address of the host.</summary>
    public static StoredHyperVRule Stored { get; } = new(
        "example-web", "Example web", Creator.ToString("B"), "TCP", ["8443"], "Inbound", "Allow", "True", 2, "Any",
        ["198.51.100.7"], ["198.51.100.0/24", "2001:db8:1::/48"], ["Any"], "Local", "OK");

    /// <summary>Gets the declared ranges of the peers.</summary>
    public string[] Ranges { get; init; } = [.. Declaration.RemoteAddresses];

    /// <summary>Gets the declared address command.</summary>
    public string[] AddressCommand { get; init; } = [.. Declaration.LocalAddressCommand];

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets the output of the address command.</summary>
    public string Reported { get; set; } = "198.51.100.7\r\n";

    /// <summary>Gets or sets the addresses of the network interfaces.</summary>
    public string[] Assigned { get; set; } = ["192.0.2.1", "198.51.100.7"];

    /// <summary>Gets the rules of the persistent store.</summary>
    public List<StoredHyperVRule> Persistent { get; } = [];

    /// <summary>Gets the rules of the active store.</summary>
    public List<StoredHyperVRule> Active { get; } = [];

    /// <summary>Gets the writes so far.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>Gets or sets what happens when the active store was read.</summary>
    public Action AfterRead { get; set; } = static () => { };

    /// <summary>Puts a rule into both stores.</summary>
    public HyperVScenario With(StoredHyperVRule rule)
    {
        Persistent.Add(rule);
        Active.Add(rule);
        return this;
    }

    /// <summary>Creates the step for this host.</summary>
    public HyperVFirewallStep Step(string distribution = "example") => new(
        new HyperVFirewallDeclaration(Creator, Ranges, [Rule], AddressCommand), distribution, Runner, this)
    {
        AssignedAddresses = () => [.. Assigned.Select(IPAddress.Parse)],
    };

    /// <inheritdoc />
    public Task<StoredHyperVRule[]> Read(string store, CancellationToken cancellationToken)
    {
        var rules = (store == "PersistentStore" ? Persistent : Active).ToArray();
        if (store == "ActiveStore")
        {
            AfterRead();
        }

        return Task.FromResult(rules);
    }

    /// <inheritdoc />
    public Task Write(HyperVFirewallRule rule, IReadOnlyList<string> localAddresses, bool create, CancellationToken cancellationToken)
    {
        Writes.Add($"{(create ? "create" : "change")} {rule.Name} {string.Join(',', localAddresses)}");
        Persistent.Clear();
        Active.Clear();
        With(Stored with { LocalAddresses = [.. localAddresses], RemoteAddresses = Ranges });
        return Task.CompletedTask;
    }

    private ProcessOutput Answer(RecordedProcessRun run) => run.FileName switch
    {
        AddressProgram when run.Arguments is ["addresses"] => new ProcessOutput(0, Reported),
        var program when program.EndsWith("wsl.exe", StringComparison.Ordinal) => new ProcessOutput(0, "Example\r\nOther\r\n"),
        _ => throw new InvalidOperationException($"The host got {run.FileName}."),
    };
}
