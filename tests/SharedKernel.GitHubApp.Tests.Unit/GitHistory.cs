namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Builds small Git histories for the commit reader tests.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
internal static class GitHistory
{
    /// <summary>Creates a repository with one commit that holds <c>keep.txt</c> and returns it with the id of that commit.</summary>
    public static async Task<(TemporaryGitRepository Repository, string BaseId)> WithBase(CancellationToken ct)
    {
        var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "keep\n", "chore: base", ct);
        return (repository, await Head(repository, ct));
    }

    /// <summary>Returns the id of the current commit.</summary>
    public static async Task<string> Head(TemporaryGitRepository repository, CancellationToken ct)
    {
        var output = await repository.RunGit(["rev-parse", "HEAD"], ct);
        return output.Trim();
    }

    /// <summary>Stages everything and commits it with <paramref name="message"/>, allowing an empty commit.</summary>
    public static async Task CommitAll(TemporaryGitRepository repository, string message, CancellationToken ct)
    {
        await repository.RunGit(["add", "-A"], ct);
        await repository.RunGit(["commit", "--quiet", "--allow-empty", "--message", message], ct);
    }
}
