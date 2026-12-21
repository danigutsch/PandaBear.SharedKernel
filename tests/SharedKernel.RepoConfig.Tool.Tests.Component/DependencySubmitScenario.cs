namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository workspace for <c>dependency submit</c> whose commands run outside it, so a relative snapshot path
/// resolves only through <c>--root</c>.
/// </summary>
/// <remarks>The scenario never asserts: the test asserts on the <see cref="CommandRun"/>.</remarks>
internal sealed class DependencySubmitScenario : IDisposable
{
    private readonly TemporaryRepoConfigWorkspace _workspace = new();

    private DependencySubmitScenario()
    {
    }

    /// <summary>Gets the absolute path of the workspace directory.</summary>
    public string RootPath => _workspace.RootPath;

    /// <summary>Creates a workspace with no snapshot file.</summary>
    public static DependencySubmitScenario WithoutSnapshot() => new();

    /// <summary>Creates a workspace with a snapshot file.</summary>
    /// <param name="relativePath">The workspace-relative path of the snapshot.</param>
    /// <param name="content">The text of the snapshot.</param>
    public static DependencySubmitScenario WithSnapshot(string relativePath, string content)
    {
        var scenario = new DependencySubmitScenario();
        scenario._workspace.WriteFile(relativePath, content);
        return scenario;
    }

    /// <summary>Runs the command line with <c>--root</c> set to the workspace and returns what it wrote.</summary>
    /// <param name="args">The command-line arguments before <c>--root</c>.</param>
    public async Task<CommandRun> Run(params string[] args) => await Run(httpClient: null, args);

    /// <summary>Runs the command line with <c>--root</c> set to the workspace and the given HTTP client.</summary>
    /// <param name="httpClient">The client the tool uses for GitHub requests, or <see langword="null"/> for the default.</param>
    /// <param name="args">The command-line arguments before <c>--root</c>.</param>
    public async Task<CommandRun> Run(HttpClient? httpClient, params string[] args)
    {
        string[] commandLine = [.. args, "--root", RootPath];
        return await RepoConfigToolRunner.Capture(commandLine, Path.GetTempPath(), httpClient, TestContext.Current.CancellationToken);
    }

    /// <summary>Deletes the workspace.</summary>
    public void Dispose() => _workspace.Dispose();
}
