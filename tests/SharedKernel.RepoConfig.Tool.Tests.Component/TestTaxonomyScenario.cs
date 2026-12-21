namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A tracked repository with a test taxonomy inventory, in which the command line runs.
/// </summary>
/// <remarks>
/// <see cref="TestTaxonomyTestRepository"/> builds the repository; this scenario owns its lifetime and runs commands in
/// it. It never asserts: the test asserts on the <see cref="CommandRun"/>.
/// </remarks>
internal sealed class TestTaxonomyScenario : IDisposable
{
    private TestTaxonomyScenario(TemporaryGitRepository repository)
    {
        Repository = repository;
    }

    /// <summary>Gets the repository for helpers that edit or stage its files.</summary>
    public TemporaryGitRepository Repository { get; }

    /// <summary>Gets the absolute path of the repository.</summary>
    public string RootPath => Repository.RootPath;

    /// <summary>Creates a repository whose inventory declares one suite.</summary>
    /// <param name="suite">The suite declaration as JSON.</param>
    /// <param name="projectName">The test project name.</param>
    public static async Task<TestTaxonomyScenario> WithSuite(string suite, string projectName = "Widget.Tests.Unit") =>
        new(await TestTaxonomyTestRepository.Create(suite, TestContext.Current.CancellationToken, projectName));

    /// <summary>Stages the policy that the Project-aware check reads.</summary>
    /// <param name="policy">The policy as JSON.</param>
    public async Task StageProjectPolicy(string policy) =>
        await TestTaxonomyTestRepository.StageProjectPolicy(Repository, policy, TestContext.Current.CancellationToken);

    /// <summary>Runs the command line in the repository and returns what it wrote.</summary>
    /// <param name="args">The command-line arguments.</param>
    public async Task<CommandRun> Run(params string[] args) => await Run(httpClient: null, args);

    /// <summary>Runs the command line in the repository with the given HTTP client.</summary>
    /// <param name="httpClient">The client the tool uses for GitHub requests, or <see langword="null"/> for the default.</param>
    /// <param name="args">The command-line arguments.</param>
    public async Task<CommandRun> Run(HttpClient? httpClient, params string[] args) =>
        await RepoConfigToolRunner.Capture(args, RootPath, httpClient, TestContext.Current.CancellationToken);

    /// <summary>Deletes the repository.</summary>
    public void Dispose() => Repository.Dispose();
}
