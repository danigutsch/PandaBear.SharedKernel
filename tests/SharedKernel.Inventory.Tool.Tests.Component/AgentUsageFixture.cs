using System.CommandLine;
using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>metrics agent-usage</c> with the sample declaration against a fake store that answers by query text.</summary>
internal sealed class AgentUsageFixture : IDisposable
{
    /// <summary>The counter of the sample's harness that also counts cached tokens.</summary>
    public const string CachingMetric = "claude_code_token_usage_tokens_total";

    /// <summary>The counter of the sample's harness with other label names.</summary>
    public const string PlainMetric = "gen_ai_client_token_usage_total";

    private readonly TemporaryDirectory directory = new();
    private readonly DelegateHttpMessageHandler handler;
    private readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);

    /// <summary>Creates the fixture.</summary>
    public AgentUsageFixture() => handler = new(Handle);

    /// <summary>Gets every query expression the store received.</summary>
    public List<string> Queries { get; } = [];

    /// <summary>Gets the <c>Authorization</c> header of every request.</summary>
    public List<string?> Logins { get; } = [];

    /// <summary>Gets or sets whether the store fails with a transport error.</summary>
    public bool Fault { get; set; }

    /// <summary>Gets or sets the status of every answer.</summary>
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>Makes a query of <paramref name="metric"/> answer with these series, as native instant result JSON.</summary>
    public void Series(string metric, string result) => answers[metric] = result;

    /// <summary>Runs the command with the sample declaration, in which <paramref name="from"/> is replaced by <paramref name="to"/>.</summary>
    public async Task<ScreenedRun> Run(string[] arguments, string? from = null, string? to = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var declaration = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "agent-usage.yaml"), ct);
        if (from is not null)
        {
            declaration.ShouldContain(from, StringComparison.Ordinal);
            declaration = declaration.Replace(from, to, StringComparison.Ordinal);
        }

        var path = Path.Join(directory.Path, "private-usage.yml");
        await File.WriteAllTextAsync(path, declaration, ct);
        var root = new RootCommand { MetricCommandLine.Create(() => handler) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["metrics", "agent-usage", "--site", path, .. arguments]));
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, new Screening([run.Output + run.Error], ["private-usage", "metrics.example.test", "private store"]));
    }

    /// <summary>Releases the transport and the temporary directory.</summary>
    public void Dispose()
    {
        handler.Dispose();
        directory.Dispose();
    }

    private Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        Logins.Add(request.Headers.Authorization?.ToString());
        var query = request.RequestUri!.Query.TrimStart('?').Split('&').First(static part => part.StartsWith("query=", StringComparison.Ordinal));
        var expression = Uri.UnescapeDataString(query["query=".Length..]);
        Queries.Add(expression);
        if (Fault)
        {
            throw new HttpRequestException("private store address");
        }

        var result = answers.FirstOrDefault(pair => expression.Contains(pair.Key, StringComparison.Ordinal)).Value ?? "[]";
        return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("{\"status\":\"success\",\"data\":{\"resultType\":\"vector\",\"result\":" + result + "}}") });
    }
}
