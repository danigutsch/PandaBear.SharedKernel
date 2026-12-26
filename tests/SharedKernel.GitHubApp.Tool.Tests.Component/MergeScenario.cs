using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>
/// A local repository whose fetched branches <c>origin/feature/upper</c> and <c>origin/feature/lower</c> each hold one
/// commit after a shared base, a fake GitHub with the same tips, and an owner-only token file.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class MergeScenario : IDisposable
{
    private readonly TemporaryGitRepository _repository;

    private MergeScenario(TemporaryGitRepository repository, string upperTip, string lowerTip)
    {
        _repository = repository;
        UpperTip = upperTip;
        LowerTip = lowerTip;
        Tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        Tool.Install();
        Tool.GitHub.Heads["feature/upper"] = upperTip;
        Tool.GitHub.Heads["feature/lower"] = lowerTip;
        TokenFile = Path.Combine(Tool.Home, "token");
        GitHubApp.TokenFile.Write(TokenFile, FakeGitHub.Secret);
    }

    /// <summary>Gets the tool, whose working directory is the repository.</summary>
    public ToolHarness Tool { get; }

    /// <summary>Gets the token file.</summary>
    public string TokenFile { get; }

    /// <summary>Gets the commit of <c>origin/feature/upper</c>.</summary>
    public string UpperTip { get; }

    /// <summary>Gets the commit of <c>origin/feature/lower</c>.</summary>
    public string LowerTip { get; }

    /// <summary>Creates the repository. The lower branch changes <paramref name="lowerFile"/>, the upper branch <c>u.txt</c>.</summary>
    public static async Task<MergeScenario> Create(string lowerFile = "l.txt")
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new TemporaryGitRepository();
        await repository.Initialize(ct).ConfigureAwait(false);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct).ConfigureAwait(false);
        var trunkText = await repository.RunGit(["rev-parse", "--abbrev-ref", "HEAD"], ct).ConfigureAwait(false);
        var trunk = trunkText.Trim();
        await repository.RunGit(["checkout", "--quiet", "-b", "upper"], ct).ConfigureAwait(false);
        await repository.Commit("u.txt", "u\n", "feat: upper", ct).ConfigureAwait(false);
        var upperText = await repository.RunGit(["rev-parse", "HEAD"], ct).ConfigureAwait(false);
        var upper = upperText.Trim();
        await repository.RunGit(["checkout", "--quiet", "-b", "lower", trunk], ct).ConfigureAwait(false);
        await repository.Commit(lowerFile, "l\n", "fix: lower", ct).ConfigureAwait(false);
        var lowerText = await repository.RunGit(["rev-parse", "HEAD"], ct).ConfigureAwait(false);
        var lower = lowerText.Trim();
        await repository.RunGit(["update-ref", "refs/remotes/origin/feature/upper", upper], ct).ConfigureAwait(false);
        await repository.RunGit(["update-ref", "refs/remotes/origin/feature/lower", lower], ct).ConfigureAwait(false);
        return new MergeScenario(repository, upper, lower);
    }

    /// <summary>Makes the fake answer the tree that a local merge of the two tips has.</summary>
    public async Task AnswerTheLocalTree()
    {
        var tree = await _repository.RunGit(["merge-tree", "--write-tree", UpperTip, LowerTip], TestContext.Current.CancellationToken).ConfigureAwait(false);
        Tool.GitHub.MergeTree = tree.Trim();
    }

    /// <summary>Points a fetched branch at another commit.</summary>
    public async Task Fetched(string branch, string commit) =>
        await _repository.RunGit(["update-ref", "refs/remotes/origin/" + branch, commit], TestContext.Current.CancellationToken).ConfigureAwait(false);

    /// <summary>Merges <c>feature/lower</c> into <c>feature/upper</c> with the token file.</summary>
    public async Task<ToolResult> Merge(params string[] more) => await MergeFrom("feature/lower", more).ConfigureAwait(false);

    /// <summary>Merges <paramref name="from"/> into <c>feature/upper</c> with the token file.</summary>
    public async Task<ToolResult> MergeFrom(string from, params string[] more) =>
        await Tool.Run(["merge", "--repo", "o/r", "--branch", "feature/upper", "--from", from, "--token-file", TokenFile, .. more]).ConfigureAwait(false);

    /// <inheritdoc />
    public void Dispose()
    {
        Tool.Dispose();
        _repository.Dispose();
    }
}
