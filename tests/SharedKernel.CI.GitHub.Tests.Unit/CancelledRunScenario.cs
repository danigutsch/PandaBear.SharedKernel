using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>
/// A pull request whose head commit has two runs of one workflow. Run 200 is the newer one and was cancelled three seconds
/// after it started; run 100 started with it and succeeded later. A test changes what makes its case differ.
/// </summary>
internal sealed class CancelledRunScenario : IDisposable
{
    /// <summary>The ID of the cancelled run.</summary>
    public const long RunId = 200;

    /// <summary>The head commit of the runs.</summary>
    public const string HeadSha = "1111111111111111111111111111111111111111";

    private const string Repository = "https://api.github.com/repos/owner/name";

    /// <summary>The addresses of the requests of a complete decision and its rerun, in order.</summary>
    public static readonly string[] AllRequests =
    [
        Repository + "/actions/runs/200",
        Repository + "/actions/workflows/7/runs?event=pull_request&head_sha=" + HeadSha + "&per_page=100",
        Repository + "/pulls?state=open&head=owner%3Afeat%2Fa%26b&per_page=100",
        Repository + "/actions/runs/200/rerun",
    ];

    private static readonly JsonSerializerOptions SnakeCase = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly TestHttpMessageHandler _handler = new();

    /// <summary>Gets when the cancelled run started.</summary>
    public static DateTimeOffset Start { get; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    /// <summary>Gets or sets the run that the caller names.</summary>
    public WorkflowRun Run { get; set; } = CreateRun(RunId) with { Conclusion = "cancelled", UpdatedAt = Start.AddSeconds(3) };

    /// <summary>Gets the other runs of the workflow on the head commit.</summary>
    public List<WorkflowRun> OtherRuns { get; } = [CreateRun(100)];

    /// <summary>Gets the head commits of the open pull requests of the branch.</summary>
    public List<string> OpenPullRequestHeads { get; } = [HeadSha];

    /// <summary>Gets or sets how GitHub answers the rerun request.</summary>
    public HttpStatusCode RerunStatus { get; set; } = HttpStatusCode.Created;

    /// <summary>Gets the addresses that were requested, in order.</summary>
    public IEnumerable<string> RequestedUrls => _handler.Requests.Select(static request => request.Message.RequestUri!.AbsoluteUri);

    /// <summary>Gets the method and token of each request, in order.</summary>
    public IEnumerable<string> RequestedMethods => _handler.Requests.Select(static request => request.Method + " " + request.Message.Headers.Authorization);

    /// <summary>Creates a run on the head commit that started with the cancelled one and succeeded twenty minutes later.</summary>
    public static WorkflowRun CreateRun(long id) => new(
        id, 7, "pull_request", "completed", "success", HeadSha, "feat/a&b", new WorkflowRunRepository("owner/name"), 1, Start, Start.AddMinutes(20));

    /// <summary>Creates a client for <c>owner/name</c> that sends the token <c>secret</c> through <paramref name="handler"/>.</summary>
    public static GitHubWorkflowRuns CreateClient(TestHttpMessageHandler handler) =>
        new(handler, "owner/name", new ProductInfoHeaderValue("sharedkernel-test", "1.0"), "secret");

    /// <summary>Asks for the rerun of the cancelled run, with GitHub answering as the scenario describes.</summary>
    public async Task<CancelledRunOutcome> Rerun()
    {
        _handler.EnqueueJson(HttpStatusCode.OK, Json(Run));
        _handler.EnqueueJson(HttpStatusCode.OK, Json(new { TotalCount = 2, WorkflowRuns = OtherRuns.Append(Run).OrderByDescending(static run => run.Id) }));
        _handler.EnqueueJson(HttpStatusCode.OK, Json(OpenPullRequestHeads.Select(static sha => new { Number = 1, Head = new { Sha = sha } })));
        _handler.Enqueue(new HttpResponseMessage(RerunStatus));
        using var runs = CreateClient(_handler);
        return await runs.RerunCancelledDuplicate(RunId, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _handler.Dispose();

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, SnakeCase);
}
