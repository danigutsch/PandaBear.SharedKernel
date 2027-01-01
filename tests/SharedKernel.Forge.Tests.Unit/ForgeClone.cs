using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>A clone on <c>main</c> with one commit, and the bare repository that is its <c>origin</c>, which stands for the forge.</summary>
internal sealed class ForgeClone : IDisposable
{
    private readonly TemporaryDirectory _remote = new();

    private ForgeClone()
    {
    }

    /// <summary>Gets the clone.</summary>
    public TemporaryGitRepository Clone { get; } = new();

    /// <summary>Gets the clone as the engine runs <c>git</c> in it.</summary>
    public GitClone Git => new(Clone.RootPath, PathExecutableResolver.Default, static _ => null);

    /// <summary>Creates the two repositories with <c>base.txt</c> on <c>main</c>.</summary>
    public static async Task<ForgeClone> Create(CancellationToken ct)
    {
        var scenario = new ForgeClone();
        await scenario.Clone.RunGit(["init", "--quiet", "--bare", scenario._remote.Path], ct);
        await scenario.Clone.Initialize(ct);
        await scenario.Clone.RunGit(["symbolic-ref", "HEAD", "refs/heads/main"], ct);
        await scenario.Clone.Commit("base.txt", "base\n", "chore: base", ct);
        await scenario.Clone.RunGit(["remote", "add", "origin", scenario._remote.Path], ct);
        await scenario.Clone.RunGit(["push", "--quiet", "origin", "main"], ct);
        return scenario;
    }

    /// <summary>
    /// Creates the branch <paramref name="name"/> from <paramref name="from"/> with one commit that writes <paramref name="file"/>,
    /// pushes it, and returns it as pull request <paramref name="number"/> onto <paramref name="from"/>. The clone stays on <c>main</c>.
    /// </summary>
    public async Task<QueuedPullRequest> Branch(long number, string name, string from, string file, string content, CancellationToken ct)
    {
        await Clone.RunGit(["checkout", "--quiet", "-B", name, from], ct);
        await Clone.Commit(file, content, $"feat: {name}", ct);
        await Clone.RunGit(["push", "--quiet", "origin", name], ct);
        await Clone.RunGit(["checkout", "--quiet", "main"], ct);
        return Rows.Row(number, head: name, @base: from) with { Sha = await Local(name, ct) };
    }

    /// <summary>Commits <paramref name="file"/> on <c>main</c> and pushes it, so every branch is behind.</summary>
    public async Task AdvanceTrunk(string file, string content, CancellationToken ct)
    {
        await Clone.Commit(file, content, "feat: trunk moves", ct);
        await Clone.RunGit(["push", "--quiet", "origin", "main"], ct);
    }

    /// <summary>Returns the commit that <paramref name="revision"/> names in the clone.</summary>
    public async Task<string> Local(string revision, CancellationToken ct)
    {
        var output = await Clone.RunGit(["rev-parse", revision], ct);
        return output.Trim();
    }

    /// <summary>Returns the commit of a branch on the remote.</summary>
    public async Task<string> Remote(string branch, CancellationToken ct)
    {
        var output = await Clone.RunGit(["--git-dir", _remote.Path, "rev-parse", $"refs/heads/{branch}"], ct);
        return output.Trim();
    }

    /// <summary>Returns the subjects of the commits of <paramref name="range"/> on the remote, newest first.</summary>
    public async Task<string[]> RemoteSubjects(string range, CancellationToken ct, bool firstParent = false)
    {
        var output = await Clone.RunGit(["--git-dir", _remote.Path, "log", "--format=%s", .. firstParent ? (string[])["--first-parent"] : [], range], ct);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Clone.Dispose();
        _remote.Dispose();
    }
}
