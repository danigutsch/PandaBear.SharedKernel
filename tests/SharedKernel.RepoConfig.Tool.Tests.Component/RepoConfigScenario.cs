namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository workspace that tests of the repo config command line start from, with named starting states and one
/// act method that runs a command against it.
/// </summary>
/// <remarks>
/// The scenario owns the temporary directory, the output writers and the initialization step, so a test states only
/// what makes its case differ. It never asserts: the test asserts on the <see cref="CommandRun"/> that
/// <see cref="Run(string[])"/> returns.
/// </remarks>
internal sealed class RepoConfigScenario : IDisposable
{
    private readonly TemporaryRepoConfigWorkspace _workspace = new();

    private RepoConfigScenario()
    {
    }

    /// <summary>Gets the workspace for helpers that edit or inspect its files.</summary>
    public TemporaryRepoConfigWorkspace Workspace => _workspace;

    /// <summary>Gets the absolute path of the workspace directory.</summary>
    public string RootPath => _workspace.RootPath;

    /// <summary>Creates an empty workspace on which <c>init</c> has not run.</summary>
    public static RepoConfigScenario Uninitialized() => new();

    /// <summary>Creates a workspace on which <c>init</c> has run and succeeded.</summary>
    /// <exception cref="Xunit.Sdk.XunitException">Thrown when <c>init</c> fails, so the starting state is never silently wrong.</exception>
    public static async Task<RepoConfigScenario> Initialized()
    {
        var scenario = new RepoConfigScenario();
        try
        {
            (await scenario.Run("init")).ShouldSucceed("The scenario's starting state needs a successful init.");
            return scenario;
        }
        catch
        {
            scenario.Dispose();
            throw;
        }
    }

    /// <summary>Replaces text in a workspace-relative file and fails when the text is not there.</summary>
    /// <param name="relativePath">The workspace-relative path of the file.</param>
    /// <param name="oldText">The text to replace, compared ordinally.</param>
    /// <param name="newText">The replacement text.</param>
    public void Replace(string relativePath, string oldText, string newText)
    {
        var text = _workspace.ReadFile(relativePath);
        text.ShouldContain(oldText, StringComparison.Ordinal, $"{relativePath} should contain the text that the scenario replaces.");
        _workspace.WriteFile(relativePath, text.Replace(oldText, newText, StringComparison.Ordinal));
    }

    /// <summary>Runs the command line with <c>--root</c> set to the workspace and returns what it wrote.</summary>
    /// <param name="args">The command-line arguments before <c>--root</c>.</param>
    public async Task<CommandRun> Run(params string[] args) => await Run(httpClient: null, args);

    /// <summary>Runs the command line with <c>--root</c> set to the workspace and the given HTTP client.</summary>
    /// <param name="httpClient">The client the tool uses for GitHub requests, or <see langword="null"/> for the default.</param>
    /// <param name="args">The command-line arguments before <c>--root</c>.</param>
    public async Task<CommandRun> Run(HttpClient? httpClient, params string[] args)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        string[] commandLine = [.. args, "--root", RootPath];
        var exitCode = await RepoConfigToolRunner.Run(commandLine, output, error, RootPath, httpClient, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Deletes the workspace.</summary>
    public void Dispose() => _workspace.Dispose();
}
