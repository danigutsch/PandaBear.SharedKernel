using System.CommandLine;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Processes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Supplies two independent administration sessions and two authoritative DNS listeners to the real command.</summary>
internal sealed class DnsTransferFlowFixture : IDisposable, IExecutableResolver, IProcessRunner
{
    private readonly TemporaryDirectory _directory = new();
    private readonly TestHttpMessageHandler _primary = new();
    private readonly TestHttpMessageHandler _secondary = new();
    private readonly string _file;
    private readonly DnsTransferPair _pair = DnsTransferStateFixture.Pair;
    private int _clients;

    /// <summary>Creates a private synthetic record declaration.</summary>
    internal DnsTransferFlowFixture()
    {
        _file = Path.Combine(_directory.Path, "records.yaml");
        File.WriteAllText(_file, """{"technitium_dns":{"zones":[{"name":"lab.test","records":[{"name":"node.lab.test","ip":"192.0.2.21","ttl":480}]}]}}""");
    }

    /// <summary>Selects one wire observation to disagree on the secondary.</summary>
    internal string? WrongData { get; set; }
    /// <summary>Makes secondary wire data current only after its native refresh request.</summary>
    internal bool RecoverAfterResync { get; set; }
    /// <summary>Makes only the secondary login fail.</summary>
    internal bool BadSecondaryCredential { get; set; }
    /// <summary>Simulates a missing independent authoritative client.</summary>
    internal bool DisableDig { get; set; }
    /// <summary>Credential reference result for the primary role.</summary>
    internal string? PrimaryPassword { get; set; } = "first";
    /// <summary>Writes an invalid site declaration.</summary>
    internal void InvalidateInventory() => File.WriteAllText(_file, "bad: {}");
    /// <summary>Recorded primary administration request paths.</summary>
    internal IReadOnlyList<string> PrimaryRequests => _primary.Requests.Select(x => x.PathAndQuery).ToList();
    /// <summary>Recorded secondary administration request paths.</summary>
    internal IReadOnlyList<string> SecondaryRequests => _secondary.Requests.Select(x => x.PathAndQuery).ToList();

    /// <inheritdoc />
    public string? Find(string command) => !DisableDig && command == "dig" ? Path.Combine(_directory.Path, "dig") : null;

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        var type = startInfo.ArgumentList[startInfo.ArgumentList.IndexOf("-t") + 1];
        var isCopy = startInfo.ArgumentList.Contains("@" + _pair.SecondaryAddress);
        var mismatched = isCopy && WrongData == type && !(RecoverAfterResync && SecondaryRequests.Contains("/api/zones/resync", StringComparer.Ordinal));
        var answer = type == "SOA"
            ? "lab.test. 900 CLASS1 TYPE6 \\# 22 0000" + (mismatched ? "00000013" : "00000012") + new string('0', 32)
            : "node.lab.test. 480 CLASS1 TYPE1 \\# 4 " + (mismatched ? "C000020F" : "C0000215");
        return Task.FromResult(new ProcessOutput(0, ";; ->>HEADER<<- opcode: QUERY, status: NOERROR, id: 21\n;; flags: qr aa; QUERY: 1\n;; ANSWER SECTION:\n" + answer));
    }

    /// <summary>Queues both independent disposable sessions.</summary>
    internal void Login()
    {
        _primary.EnqueueJson(HttpStatusCode.OK, TechnitiumLogin.Json("first-session"));
        _secondary.EnqueueJson(BadSecondaryCredential ? HttpStatusCode.Forbidden : HttpStatusCode.OK, TechnitiumLogin.Json("second-session"));
    }

    /// <summary>Queues a primary session whose account holds Administration rights, and an ordinary secondary session, then the primary logout.</summary>
    internal void LoginWithAdministration()
    {
        _primary.EnqueueJson(HttpStatusCode.OK, TechnitiumLogin.Json("first-session", (true, false, false)));
        _primary.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
    }

    /// <summary>Queues both authority settings and zone snapshots.</summary>
    internal void Snapshot(bool staleNotify = false, bool wrongSource = false, bool wrongRole = false)
    {
        foreach (var (client, role) in new[] { (_primary, "Primary"), (_secondary, wrongRole ? "Primary" : "Secondary") })
        {
            DnsTransferStateFixture.Keys(client, DnsTransferStateFixture.Key(_pair.KeyName, "a2V5", "hmac-sha256"));
            var zone = DnsTransferStateFixture.Index(role)["lab.test"].AsObject();
            zone["name"] = "lab.test";
            DnsTransferStateFixture.Queue(client, new() { ["zones"] = new JsonArray(zone) });
        }

        if (!wrongRole)
        {
            var primary = DnsTransferStateFixture.Primary();
            primary["notifyFailed"] = staleNotify;
            var secondary = DnsTransferStateFixture.Secondary();
            if (wrongSource)
            {
                secondary["primaryNameServerAddresses"] = new JsonArray(_pair.SecondaryAddress);
            }

            DnsTransferStateFixture.Queue(_primary, primary);
            DnsTransferStateFixture.Queue(_secondary, secondary);
        }
    }

    /// <summary>Queues acceptance of a secondary transfer refresh.</summary>
    internal void Resync() => _secondary.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");

    /// <summary>Queues the owned secondary settings update.</summary>
    internal void InstallSecondary() => _secondary.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");

    /// <summary>Queues a pre-write key reread for each authority.</summary>
    internal void MatchingKeys()
    {
        foreach (var client in new[] { _primary, _secondary })
        {
            DnsTransferStateFixture.Keys(client, DnsTransferStateFixture.Key(_pair.KeyName, "a2V5", "hmac-sha256"));
        }
    }

    /// <summary>Queues closure of the opened administrative sessions.</summary>
    internal void Logout(bool both = true)
    {
        _primary.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        if (both)
        {
            _secondary.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        }
    }

    /// <summary>Runs the public command with both independent transports.</summary>
    internal async Task<(int Exit, JsonObject Report, string Error)> Invoke(string mode)
    {
        var command = DnsTransferCommandLine.Create(new(() => _clients++ == 0 ? _primary : _secondary,
            k => k switch { "DNS_TRANSFER_PRIMARY_PASSWORD" => PrimaryPassword, "DNS_TRANSFER_SECONDARY_PASSWORD" => "second", _ => "key" }, this, this));
        var root = new RootCommand { command };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["dns-transfer", mode, "--records", _file, "--primary-api", _pair.PrimaryOrigin, "--secondary-api", _pair.SecondaryOrigin,
                "--primary-address", _pair.PrimaryAddress, "--secondary-address", _pair.SecondaryAddress, "--key-name", _pair.KeyName, "--primary-user", "primary-service", "--secondary-user", "secondary-service"])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var value = output.ToString();
        return (result, value.Length == 0 ? [] : JsonNode.Parse(value)!.AsObject(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _primary.Dispose();
        _secondary.Dispose();
        _directory.Dispose();
    }
}
