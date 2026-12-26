using System.Net;
using System.Text.Json;

namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>
/// A pull request whose head commit has one completed run of <c>PR Metadata</c>, run 100, and one of <c>Validation</c>,
/// run 200. A test changes what makes its case differ.
/// </summary>
internal sealed class PullRequestRunsScenario : IDisposable
{
    /// <summary>The address of the list of the pull request runs on the head commit.</summary>
    public const string ListRequest =
        "https://api.github.com/repos/owner/name/actions/runs?event=pull_request&head_sha=" + CancelledRunScenario.HeadSha + "&per_page=100";

    private static readonly JsonSerializerOptions SnakeCase = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly TestHttpMessageHandler _handler = new();

    /// <summary>Gets the pull request runs on the head commit.</summary>
    public List<WorkflowRun> Runs { get; } = [CreateRun(100, "PR Metadata"), CreateRun(200, "Validation")];

    /// <summary>Gets or sets how GitHub answers a rerun request.</summary>
    public HttpStatusCode RerunStatus { get; set; } = HttpStatusCode.Created;

    /// <summary>Gets the method and address of each request, in order.</summary>
    public IEnumerable<string> Requests => _handler.Requests.Select(static request => request.Method + " " + request.Message.RequestUri!.AbsoluteUri);

    /// <summary>Creates a completed run of the workflow <paramref name="name"/> on the head commit.</summary>
    public static WorkflowRun CreateRun(long id, string? name) =>
        CancelledRunScenario.CreateRun(id) with { Name = name };

    /// <summary>Returns the request that reruns the run <paramref name="id"/>.</summary>
    public static string RerunRequest(long id) => $"POST https://api.github.com/repos/owner/name/actions/runs/{id}/rerun";

    /// <summary>Asks for the rerun of the newest run of each of <paramref name="workflows"/>, with GitHub answering as the scenario describes.</summary>
    public async Task<IReadOnlyList<PullRequestRunOutcome>> Rerun(params string[] workflows)
    {
        _handler.EnqueueJson(HttpStatusCode.OK, JsonSerializer.Serialize(new { TotalCount = Runs.Count, WorkflowRuns = Runs }, SnakeCase));
        foreach (var _ in workflows)
        {
            _handler.Enqueue(new HttpResponseMessage(RerunStatus));
        }

        using var runs = CancelledRunScenario.CreateClient(_handler);
        return await runs.RerunPullRequestRuns(CancelledRunScenario.HeadSha, workflows, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _handler.Dispose();
}
