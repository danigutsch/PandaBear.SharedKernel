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
        var result = await TestProcess.Run(dotnet, Repository.RootPath, arguments, TestContext.Current.CancellationToken, WithoutASigningKey(Repository.InstallOldGit()));
        return new ToolResult(result.ExitCode, result.StandardOutput, result.StandardError);
    }

    /// <summary>Hides the variables that make the command refuse to run, such as those of an agent's session.</summary>
    private static Dictionary<string, string?> WithoutASigningKey(IReadOnlyDictionary<string, string?> variables)
    {
        string[] refused = ["GIT_CONFIG_COUNT", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_GLOBAL", "GIT_CONFIG_SYSTEM", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL"];
        Dictionary<string, string?> result = new(variables, StringComparer.Ordinal);
        foreach (var name in refused)
        {
            result[name] = null;
        }

        return result;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Tool.Dispose();
        Repository.Dispose();
    }
}
