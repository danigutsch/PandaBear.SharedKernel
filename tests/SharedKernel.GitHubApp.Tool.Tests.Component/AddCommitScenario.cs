using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>The tool in the repository of a maintainer who adds commits to a published branch.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class AddCommitScenario : IDisposable
{
    private AddCommitScenario(PublishedBranchRepository repository)
    {
        Repository = repository;
        Tool = new ToolHarness { WorkingDirectory = repository.RootPath };
    }

    /// <summary>Gets the maintainer's repository and its remote.</summary>
    public PublishedBranchRepository Repository { get; }

    /// <summary>Gets the tool, whose working directory is the maintainer's repository.</summary>
    public ToolHarness Tool { get; }

    /// <summary>Creates the repository, its remote and the tool.</summary>
    public static async Task<AddCommitScenario> Create() => new(await PublishedBranchRepository.Create());

    /// <summary>Runs <c>add-commit</c> for the published branch.</summary>
    public async Task<ToolResult> AddCommit(params string[] more) => await Tool.Run(["add-commit", "--branch", PublishedBranchRepository.Branch, .. more]);

    /// <summary>Runs <c>add-commit</c> in a process of its own that finds a <c>git</c> whose <c>merge-tree</c> refuses its options, as an old version does.</summary>
    public async Task<ToolResult> AddCommitWithAnOldGit(params string[] more)
    {
        var dotnet = PathExecutableResolver.Default.Find("dotnet").ShouldNotBeNull();
        string[] arguments = [typeof(GitHubAppCommandLine).Assembly.Location, "add-commit", "--branch", PublishedBranchRepository.Branch, .. more];
        var result = await TestProcess.Run(dotnet, Repository.RootPath, arguments, TestContext.Current.CancellationToken, Repository.InstallOldGit());
        return new ToolResult(result.ExitCode, result.StandardOutput, result.StandardError);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Tool.Dispose();
        Repository.Dispose();
    }
}
