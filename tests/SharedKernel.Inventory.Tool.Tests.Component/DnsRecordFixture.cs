using System.CommandLine;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Processes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Supplies independent native administration replies and expected BIND answer text to the normal CLI.</summary>
internal sealed class DnsRecordFixture : IDisposable, IProcessRunner, IExecutableResolver
{
    /// <summary>The synthetic native declaration.</summary>
    internal const string Yaml = """
        technitium_dns:
          default_record_ttl: 360
          zones:
            - name: workshop.test
              type: Primary
              allow_unmanaged:
                - {name: "lease-[!a-f]?.workshop.test", type: A, reason: DHCP}
              records:
                - {name: nas.workshop.test, ip: 192.0.2.12, comments: " owner "}
                - {name: _notes.workshop.test, type: TXT, text: salut}
                - {name: _dav._tcp.workshop.test, type: SRV, priority: 2, weight: 3, port: 9143, target: NAS.WORKSHOP.TEST.}
                - {name: stopped.workshop.test, ip: 192.0.2.79, disabled: true}
        """;

    /// <summary>An enabled address from the administration API.</summary>
    internal const string A = """{"name":"nas.workshop.test","type":"A","ttl":360,"comments":"owner","rData":{"ipAddress":"192.0.2.12"}}""";
    /// <summary>A multi-segment native text record.</summary>
    internal const string Txt = """{"name":"_notes.workshop.test","type":"TXT","ttl":360,"rData":{"characterStrings":["sa","lut"]}}""";
    /// <summary>A service record using the native target presentation.</summary>
    internal const string Srv = """{"name":"_dav._tcp.workshop.test","type":"SRV","ttl":360,"rData":{"priority":2,"weight":3,"port":9143,"target":"nas.workshop.test."}}""";
    /// <summary>An administratively disabled address.</summary>
    internal const string Disabled = """{"name":"stopped.workshop.test","type":"A","ttl":360,"disabled":true,"rData":{"ipAddress":"192.0.2.79"}}""";

    private readonly TemporaryDirectory _directory = new();
    private readonly string _file;
    private readonly List<ProcessStartInfo> _queries = [];

    /// <summary>Creates a fresh site declaration for one command invocation.</summary>
    internal DnsRecordFixture(string? ownerPattern = null)
    {
        _file = Path.Combine(_directory.Path, "records.yml");
        File.WriteAllText(_file, ownerPattern is null ? Yaml : Yaml.Replace("lease-[!a-f]?.workshop.test", ownerPattern, StringComparison.Ordinal));
    }

    /// <summary>Gets the sequence of administration requests made by the operator.</summary>
    internal TestHttpMessageHandler Api { get; } = new();

    /// <summary>Gets the independent DNS queries.</summary>
    internal IReadOnlyList<ProcessStartInfo> Queries => _queries;

    /// <summary>Gets or sets the synthetic owner whose wire data should differ from the API.</summary>
    internal string? WrongOwner { get; set; }

    /// <summary>Returns a synthetic absolute executable path without spawning a real DNS client.</summary>
    public string? Find(string command) => command == "dig" ? Path.Combine(_directory.Path, "dig") : null;

    /// <summary>Returns a direct authoritative DNS response independent of the administration transport.</summary>
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        _queries.Add(startInfo);
        var name = startInfo.ArgumentList[startInfo.ArgumentList.IndexOf("-q") + 1];
        var rdata = name switch
        {
            "nas.workshop.test." => @"TYPE1 \# 4 C000020C",
            "_notes.workshop.test." => @"TYPE16 \# 7 027361036C7574",
            "_dav._tcp.workshop.test." => @"TYPE33 \# 25 0002000323B7036E617308776F726B73686F70047465737400",
            _ => ""
        };
        var answer = name == WrongOwner ? @"TYPE1 \# 4 C000020A" : rdata;
        var body = answer.Length > 0
            ? ";; ANSWER SECTION:\n" + name + " 360 CLASS1 " + answer
            : ";; AUTHORITY SECTION:\nworkshop.test. 360 CLASS1 TYPE6 \\# 28 026E7300027270000000000100000002000000030000000400000005";
        return Task.FromResult(new ProcessOutput(0, ";; ->>HEADER<<- opcode: QUERY, status: NOERROR, id: 321\n;; flags: qr aa; QUERY: 1\n" + body));
    }

    /// <summary>Queues a disposable administrative session without logging its value.</summary>
    internal void Login() => Api.EnqueueJson(HttpStatusCode.OK, TechnitiumLogin.Json("disposable-session"));

    /// <summary>Queues a native zone listing; without a type the zone is unlisted and the follow-up read answers as the server does for an absent zone.</summary>
    internal void Zones(string? type)
    {
        var listed = type is null ? "" : """{"name":"workshop.test","type":"TYPE"}""".Replace("TYPE", type, StringComparison.Ordinal);
        Api.EnqueueJson(HttpStatusCode.OK, """{"status":"ok","response":{"zones":[ZONES]}}""".Replace("ZONES", listed, StringComparison.Ordinal));
        if (type is null)
        {
            Api.EnqueueJson(HttpStatusCode.OK, """{"status":"error","errorMessage":"No such zone was found for: workshop.test"}""");
        }
    }

    /// <summary>Queues a listing that omits the zone and the read answer the server gives an account that may not view it.</summary>
    internal void HiddenZone()
    {
        Api.EnqueueJson(HttpStatusCode.OK, """{"status":"ok","response":{"zones":[]}}""");
        Api.EnqueueJson(HttpStatusCode.OK, """{"status":"error","errorMessage":"Access was denied."}""");
    }

    /// <summary>Queues a listing that omits the zone and an unexpected answer to the follow-up read.</summary>
    /// <param name="answer">The native JSON answer to the read.</param>
    internal void UnlistedZoneAnswer(string answer)
    {
        Api.EnqueueJson(HttpStatusCode.OK, """{"status":"ok","response":{"zones":[]}}""");
        Api.EnqueueJson(HttpStatusCode.OK, answer);
    }

    /// <summary>Queues a full native zone read.</summary>
    internal void Records(params string[] data) => Api.EnqueueJson(HttpStatusCode.OK,
        """{"status":"ok","response":{"records":[RECORDS]}}""".Replace("RECORDS", string.Join(',', data), StringComparison.Ordinal));

    /// <summary>Queues native success responses for actions or session logout.</summary>
    internal void Ok(int count = 1)
    {
        for (var index = 0; index < count; index++)
        {
            Api.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        }
    }

    /// <summary>Runs a complete selected operation against both independent sources.</summary>
    internal async Task<(int Exit, JsonObject Report, string Error)> Invoke(string mode)
    {
        var operation = new DnsRecordOperator(() => Api, _ => "disposable-pass", this, this);
        var root = new RootCommand { DnsRecordCommandLine.Create(operation) };
        List<string> args = ["dns-records", mode, "--records", _file, "--api", "http://localhost:5380", "--user", "service"];
        if (mode != "plan")
        {
            args.AddRange(["--dns-server", "192.0.2.13", "--dns-port", "8053"]);
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse([.. args]).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            TestContext.Current.CancellationToken);
        var report = output.ToString();
        return (result, report.Length == 0 ? [] : JsonNode.Parse(report)!.AsObject(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Api.Dispose();
        _directory.Dispose();
    }
}
