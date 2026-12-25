using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A Git checkout at a merge commit, and the Forgejo instance that holds the commit statuses, for
/// <c>ci find-green-tree</c>. Git runs for real; the instance is in memory.
/// </summary>
internal sealed class GreenTreeScenario : IDisposable
{
    /// <summary>The context that Forgejo gives the job <c>check</c> of the workflow <c>check</c> for a pull request.</summary>
    public const string Context = "check / check (pull_request)";

    /// <summary>The value of <c>FORGEJO_TOKEN</c>.</summary>
    public const string Token = "forgejo-test-token-value";

    private readonly TemporaryDirectory _directory = new();

    private GreenTreeScenario() => Checkout = Repository;

    /// <summary>Gets the statuses of the Forgejo repository.</summary>
    public FakeForgejoCommitStatuses Forge { get; } = new();

    /// <summary>Gets the commit that was the tip of <c>main</c> before the merge, the first parent.</summary>
    public string Main { get; private set; } = string.Empty;

    /// <summary>Gets the head of the pull request, the second parent.</summary>
    public string Head { get; private set; } = string.Empty;

    /// <summary>Gets the merge commit.</summary>
    public string Merge { get; private set; } = string.Empty;

    /// <summary>Gets the directory that the command runs in.</summary>
    public string Checkout { get; private set; }

    /// <summary>Gets or sets the value of <c>FORGEJO_TOKEN</c>.</summary>
    public string? EnvironmentToken { get; set; } = Token;

    private string Repository => Path.Combine(_directory.Path, "repository");

    /// <summary>Creates a merge of a pull request that contains the tip of <c>main</c>, so the merge has the tree of its second parent only.</summary>
    public static async Task<GreenTreeScenario> Merged()
    {
        var scenario = await WithPullRequest();
        await scenario.MergePullRequest();
        return scenario;
    }

    /// <summary>Creates a merge of a pull request that lacks the last commit of <c>main</c>, so the merge has the tree of neither parent.</summary>
    public static async Task<GreenTreeScenario> MergedAfterMainMovedOn()
    {
        var scenario = await WithPullRequest();
        await scenario.Commit("moved.txt");
        await scenario.MergePullRequest();
        return scenario;
    }

    /// <summary>Replaces the checkout with a clone of the merge that holds only its last <paramref name="depth"/> generations.</summary>
    public async Task CloneShallow(int depth)
    {
        var clone = Path.Combine(_directory.Path, "clone");
        await Git("clone", "--quiet", "--depth", depth.ToString(System.Globalization.CultureInfo.InvariantCulture), new Uri(Repository).AbsoluteUri, clone);
        Checkout = clone;
    }

    /// <summary>Runs Git in the repository.</summary>
    public async Task<string> Git(params string[] arguments)
    {
        var output = await RealProcess.Run(
            "git",
            ["-c", "user.name=t", "-c", "user.email=t@example.test", "-c", "commit.gpgsign=false", .. arguments],
            Repository,
            TestContext.Current.CancellationToken);
        return output.Trim();
    }

    /// <summary>Asks about the push of the merge commit and the contexts that start with <c>check / check (</c>.</summary>
    public async Task<GreenTreeRun> Find() => await Find("--context-prefix", "check / check (");

    /// <summary>Asks about the push of the merge commit with the context options in <paramref name="arguments"/>.</summary>
    public async Task<GreenTreeRun> Find(params string[] arguments) => await FindFor("push", Merge, arguments);

    /// <summary>Asks about <paramref name="commit"/> as the event <paramref name="eventName"/> names it.</summary>
    public async Task<GreenTreeRun> FindFor(string eventName, string commit, params string[] arguments) =>
        await Invoke(["--event", eventName, "--sha", commit, .. arguments]);

    /// <summary>Runs the command for the Forgejo repository with <paramref name="arguments"/>.</summary>
    public async Task<GreenTreeRun> Invoke(string[] arguments)
    {
        var services = new CiToolServices(
            new CiMachine(new SystemProcessRunner(), PathExecutableResolver.Default, TimeProvider.System),
            static () => throw new InvalidOperationException("find-green-tree downloads nothing."),
            CandidateDownloadLimits.Default,
            () => Forge,
            name => name == "FORGEJO_TOKEN" ? EnvironmentToken : null);
        var run = await RepositoryToolInvocation.Run(
            Checkout,
            [
                "find-green-tree", "--forgejo", FakeForgejoCommitStatuses.Server, "--repository", FakeForgejoCommitStatuses.Repository,
                "--github-output", "outputs.txt", .. arguments,
            ],
            services,
            TestContext.Current.CancellationToken);
        var outputs = Path.Combine(Checkout, "outputs.txt");
        return new GreenTreeRun(run, File.Exists(outputs) ? await File.ReadAllTextAsync(outputs, TestContext.Current.CancellationToken) : string.Empty);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Forge.Dispose();
        _directory.Dispose();
    }

    private static async Task<GreenTreeScenario> WithPullRequest()
    {
        var scenario = new GreenTreeScenario();
        Directory.CreateDirectory(scenario.Repository);
        await scenario.Git("init", "--quiet", "--initial-branch", "main");
        await scenario.Commit("base.txt");
        await scenario.Git("checkout", "--quiet", "-b", "change");
        await scenario.Commit("change.txt");
        await scenario.Git("checkout", "--quiet", "main");
        return scenario;
    }

    private async Task Commit(string file)
    {
        await File.WriteAllTextAsync(Path.Combine(Repository, file), file, TestContext.Current.CancellationToken);
        await Git("add", file);
        await Git("commit", "--quiet", "-m", file);
    }

    private async Task MergePullRequest()
    {
        await Git("merge", "--quiet", "--no-ff", "-m", "merge", "change");
        Main = await Git("rev-parse", "HEAD^1");
        Head = await Git("rev-parse", "HEAD^2");
        Merge = await Git("rev-parse", "HEAD");
    }
}
