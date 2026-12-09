using System.CommandLine;
using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>metrics drill</c> commands against a declaration, a fake store that answers by query text and a clock the test sets.</summary>
internal sealed class DrillFixture : IDisposable
{
    /// <summary>A synthetic declaration: a window from 23:00 to 06:00 and a drill of 6h15m down plus ten minutes.</summary>
    internal const string Declaration = """
        version: 1
        alert: CanaryStale
        window:
          start: "23:00"
          end: "06:00"
        requiredDownSeconds: 22500
        restartMarginSeconds: 600
        restartUnit: canary-restart
        metricsUrl: http://metrics.example.test:8428
        notificationIntegration: webhook
        """;

    private readonly TemporaryDirectory directory = new();
    private readonly DelegateHttpMessageHandler handler;
    private readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);

    /// <summary>Creates the fixture.</summary>
    internal DrillFixture() => handler = new(Handle);

    /// <summary>Gets every query expression the store received.</summary>
    internal List<string> Queries { get; } = [];

    /// <summary>Gets or sets the moment of the clock, which is local time too.</summary>
    internal DateTime Now { get; set; } = new(2026, 9, 1, 0, 30, 0, DateTimeKind.Unspecified);

    /// <summary>Gets or sets whether the store fails with a transport error.</summary>
    internal bool Fault { get; set; }

    /// <summary>Gets or sets whether the command reads the system clock.</summary>
    internal bool SystemClock { get; set; }

    /// <summary>Gets or sets whether the command uses its own transport, which needs a store that really listens.</summary>
    internal bool RealTransport { get; set; }

    /// <summary>Gets or sets whether the store never answers.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets or sets the status of every answer.</summary>
    internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>Makes a query that contains <paramref name="fragment"/> answer with these series, as native instant result JSON.</summary>
    internal void Series(string fragment, string result) => answers[fragment] = "{\"status\":\"success\",\"data\":{\"resultType\":\"vector\",\"result\":" + result + "}}";

    /// <summary>Builds the arguments of a plan at a given local time.</summary>
    internal static string[] PlanArguments(string at, params string[] more) => ["plan", "--at", at, .. more];

    /// <summary>Runs one command and returns the exit code and both streams; a report gets a lookback of 12h unless it names one or <c>withoutWindow</c> is set.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> Run(string[] arguments, string declaration = Declaration, bool missing = false, bool withoutWindow = false)
    {
        string[] given = arguments is ["report", ..] && !withoutWindow && !arguments.Contains("--window") ? [.. arguments, "--window", "12h"] : arguments;
        var path = Path.Join(directory.Path, "private-drill.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { MetricCommandLine.Create(RealTransport ? null : () => handler, SystemClock ? null : new FixedLocalClock(Now)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["metrics", "drill", .. given, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("private-drill", StringComparison.Ordinal);
        transcript.ShouldNotContain("metrics.example.test", StringComparison.Ordinal);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Releases the transport and the temporary directory.</summary>
    public void Dispose()
    {
        handler.Dispose();
        directory.Dispose();
    }

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        var query = request.RequestUri!.Query.TrimStart('?').Split('&').First(static part => part.StartsWith("query=", StringComparison.Ordinal));
        var expression = Uri.UnescapeDataString(query["query=".Length..]);
        Queries.Add(expression);
        if (Fault)
        {
            throw new HttpRequestException("private store address");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        var body = answers.FirstOrDefault(pair => expression.Contains(pair.Key, StringComparison.Ordinal)).Value ?? """{"status":"success","data":{"resultType":"vector","result":[]}}""";
        return new HttpResponseMessage(Status) { Content = new StringContent(body) };
    }
}
