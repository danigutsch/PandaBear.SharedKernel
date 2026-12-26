using System.Net;
using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// The pull request of <c>fixture/machines</c> on an in-memory Forgejo instance that <c>verify-closing-issue</c> checks.
/// </summary>
/// <remarks>
/// The starting state is an open pull request with the title <c>Fixture change</c>, an empty description and the branch
/// <c>topic</c>; the instance has no issues, and <c>FORGEJO_TOKEN</c> holds the token of the repository. A test states
/// the text and the issues that make its case. The scenario never asserts. Tests that use it belong to
/// <see cref="RepoConfigToolEnvironmentGroup"/>, because it sets a process-wide variable.
/// </remarks>
internal sealed class ClosingIssueScenario : IDisposable
{
    /// <summary>The repository of the pull request.</summary>
    public const string Repository = "fixture/machines";

    /// <summary>The head commit of the pull request.</summary>
    public const string HeadCommit = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>The request that reads the pull request with the token.</summary>
    public const string PullRequestRead = Repository + "/pull-2/token";

    private readonly EnvironmentVariableScope _token = new("FORGEJO_TOKEN", ClosingIssueForge.Token);
    private string _state = "open";
    private string _title = "Fixture change";
    private string _body = string.Empty;
    private string _branch = "topic";

    private ClosingIssueScenario()
    {
    }

    /// <summary>Gets the instance.</summary>
    public ClosingIssueForge Forge { get; } = new();

    /// <summary>Gets the requests that the instance received.</summary>
    public IReadOnlyList<string> Requests => Forge.Requests;

    /// <summary>Creates the starting state.</summary>
    public static ClosingIssueScenario OpenPullRequest() => new();

    /// <summary>Sets the title of the pull request.</summary>
    public void Title(string title) => _title = title;

    /// <summary>Sets the description of the pull request.</summary>
    public void Body(string body) => _body = body;

    /// <summary>Sets the branch of the pull request.</summary>
    public void Branch(string branch) => _branch = branch;

    /// <summary>Closes the pull request.</summary>
    public void Close() => _state = "closed";

    /// <summary>Adds an open issue.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="labels">The names of its labels.</param>
    public void OpenIssue(long number, params string[] labels) =>
        Forge.Answer(Repository, "issues", number, HttpStatusCode.OK, ClosingIssueForge.IssueJson(number, "open", isPullRequest: false, labels));

    /// <summary>Adds an open issue to another repository of the instance.</summary>
    /// <param name="repository">The repository of the issue.</param>
    /// <param name="number">The issue number.</param>
    public void OpenIssueOf(string repository, long number) =>
        Forge.Answer(repository, "issues", number, HttpStatusCode.OK, ClosingIssueForge.IssueJson(number, "open", isPullRequest: false, []));

    /// <summary>Adds a closed issue.</summary>
    /// <param name="number">The issue number.</param>
    public void ClosedIssue(long number) =>
        Forge.Answer(Repository, "issues", number, HttpStatusCode.OK, ClosingIssueForge.IssueJson(number, "closed", isPullRequest: false, []));

    /// <summary>Adds an open pull request, which the issue API also answers for.</summary>
    /// <param name="number">The pull request number.</param>
    public void OtherPullRequest(long number) =>
        Forge.Answer(Repository, "issues", number, HttpStatusCode.OK, ClosingIssueForge.IssueJson(number, "open", isPullRequest: true, []));

    /// <summary>Makes the instance answer the read of an issue with a status and content.</summary>
    /// <param name="number">The issue number.</param>
    /// <param name="status">The status.</param>
    /// <param name="json">The content.</param>
    public void IssueAnswer(long number, HttpStatusCode status, string json) => Forge.Answer(Repository, "issues", number, status, json);

    /// <summary>Runs <c>verify-closing-issue</c> for the pull request.</summary>
    /// <param name="options">Options after the required ones, such as <c>--linked-label</c> and its value.</param>
    public async Task<CommandRun> Verify(params string[] options) => await VerifyHead(HeadCommit, options);

    /// <summary>Runs <c>verify-closing-issue</c> for the pull request with another head commit than it has.</summary>
    /// <param name="head">The value of <c>--head</c>.</param>
    /// <param name="options">Options after the required ones.</param>
    public async Task<CommandRun> VerifyHead(string head, params string[] options) => await Run(
        ["verify-closing-issue", "--forgejo", "https://forge.example", "--repository", Repository, "--pull-request", "2", "--head", head, .. options]);

    /// <summary>Runs the command line with the arguments as given against the instance.</summary>
    /// <param name="args">The command-line arguments.</param>
    public async Task<CommandRun> Run(IReadOnlyList<string> args)
    {
        Forge.Answer(Repository, "pulls", 2, HttpStatusCode.OK, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["number"] = 2,
            ["state"] = _state,
            ["title"] = _title,
            ["body"] = _body,
            ["head"] = new Dictionary<string, object?> { ["sha"] = HeadCommit, ["ref"] = _branch },
        }));
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var environment = new RepoConfigToolEnvironment(Path.GetTempPath()) { ForgejoHandler = Forge };
        var exitCode = await RepoConfigToolRunner.Run(args, output, error, environment, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Restores <c>FORGEJO_TOKEN</c> and disposes the instance.</summary>
    public void Dispose()
    {
        Forge.Dispose();
        _token.Dispose();
    }
}
