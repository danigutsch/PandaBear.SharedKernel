using System.CommandLine;
using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>metrics agent-usage-export</c> with a ledger in a temporary directory, a clock the test moves and a fake endpoint that keeps what it received.</summary>
internal sealed class AgentUsageExportFixture : IDisposable
{
    /// <summary>A synthetic declaration whose ledger directory does not exist yet.</summary>
    public const string Declaration = """
        version: 1
        otlpUrl: http://metrics.example.test:8428/opentelemetry/v1/metrics
        ledger: usage
        """;

    private readonly TemporaryDirectory directory = new();
    private readonly DelegateHttpMessageHandler handler;

    /// <summary>Creates the fixture.</summary>
    public AgentUsageExportFixture() => handler = new(Handle);

    /// <summary>Gets the clock.</summary>
    public RecordRunClock Clock { get; } = new();

    /// <summary>Gets every request the endpoint received: its method, address, content type and body.</summary>
    public List<(HttpMethod Method, Uri Address, string? ContentType, byte[] Body)> Requests { get; } = [];

    /// <summary>Gets the <c>Authorization</c> header of every request.</summary>
    public List<string?> Logins { get; } = [];

    /// <summary>Gets or sets whether the endpoint fails with a transport error.</summary>
    public bool Fault { get; set; }

    /// <summary>Gets or sets the status of every answer.</summary>
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets the path of the ledger.</summary>
    public string LedgerPath => Path.Join(directory.Path, "usage", "usage.jsonl");

    /// <summary>Gets the path of the totals file.</summary>
    public string TotalsPath => Path.Join(directory.Path, "usage", "totals.json");

    /// <summary>Gets the path of the file an export holds open while it runs.</summary>
    public string LockPath => Path.Join(directory.Path, "usage", "export.lock");

    /// <summary>Gets the data points of the last request.</summary>
    public List<OtlpPoint> Sent() => OtlpWire.Points(Requests[^1].Body);

    /// <summary>Appends text to the ledger as a harness would.</summary>
    /// <param name="text">The text, with its own line ends.</param>
    public void Append(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
        File.AppendAllText(LedgerPath, text);
    }

    /// <summary>Runs the command with the declaration.</summary>
    /// <param name="declaration">The declaration text.</param>
    public async Task<ScreenedRun> Run(string declaration = Declaration)
    {
        var path = Path.Join(directory.Path, "private-export.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { MetricCommandLine.Create(() => handler, Clock) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["metrics", "agent-usage-export", "--site", path]));
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, new Screening([run.Output + run.Error], ["private-export", "metrics.example.test", "private endpoint", directory.Path]));
    }

    /// <summary>Releases the transport and the temporary directory.</summary>
    public void Dispose()
    {
        handler.Dispose();
        directory.Dispose();
    }

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        Logins.Add(request.Headers.Authorization?.ToString());
        Requests.Add((request.Method, request.RequestUri!, request.Content?.Headers.ContentType?.ToString(), request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct)));
        return Fault ? throw new HttpRequestException("private endpoint address") : new HttpResponseMessage(Status);
    }
}
