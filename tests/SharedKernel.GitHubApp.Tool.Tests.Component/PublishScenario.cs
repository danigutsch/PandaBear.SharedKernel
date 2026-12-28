using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>A local repository with one commit to publish, stored credentials and an owner-only token file.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class PublishScenario : IDisposable
{
    private readonly TemporaryGitRepository _repository;

    private PublishScenario(TemporaryGitRepository repository)
    {
        _repository = repository;
        Tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        Tool.Install();
        TokenFile = Path.Combine(Tool.Home, "token");
        GitHubApp.TokenFile.Write(TokenFile, FakeGitHub.Secret);
    }

    /// <summary>Gets the tool, whose working directory is the repository.</summary>
    public ToolHarness Tool { get; }

    /// <summary>Gets the token file.</summary>
    public string TokenFile { get; }

    /// <summary>Creates the repository with a base commit and one commit after it.</summary>
    public static async Task<PublishScenario> Create()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new TemporaryGitRepository();
        await repository.Initialize(ct).ConfigureAwait(false);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct).ConfigureAwait(false);
        await repository.Commit("a.txt", "a\n", "feat: add a", ct).ConfigureAwait(false);
        return new PublishScenario(repository);
    }

    /// <summary>Publishes the commit with the token file or with a minted token.</summary>
    public async Task<ToolResult> Publish(bool withTokenFile, params string[] more) =>
        await Tool.Run(["publish", "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--force", .. withTokenFile ? ["--token-file", TokenFile] : new[] { "--directory", Tool.Credentials }, .. more]).ConfigureAwait(false);

    /// <inheritdoc />
    public void Dispose()
    {
        Tool.Dispose();
        _repository.Dispose();
    }
}
