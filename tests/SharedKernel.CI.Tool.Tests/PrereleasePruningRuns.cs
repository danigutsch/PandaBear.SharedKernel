namespace SharedKernel.CI.Tool.Tests;

/// <summary>Runs <c>prune-prereleases</c> through the real command tree against a <see cref="FakeGitHubReleasesApi"/>.</summary>
internal static class PrereleasePruningRuns
{
    /// <summary>The token that runs read from <c>GITHUB_TOKEN</c> unless a test passes another.</summary>
    public const string Token = "ghs_test-token-value";

    /// <summary>Uses <paramref name="api"/> and reads <paramref name="token"/> as <c>GITHUB_TOKEN</c>, with no <c>GH_TOKEN</c>.</summary>
    public static PrereleasePruningServices Services(FakeGitHubReleasesApi api, string? token) =>
        new(() => api, name => name == "GITHUB_TOKEN" ? token : null);

    /// <summary>Runs <c>prune-prereleases --forge github --repository</c> for the fake's repository with <paramref name="options"/>.</summary>
    public static async Task<CommandRun> Run(FakeGitHubReleasesApi api, string[] options, string? token = Token) =>
        await RunWithoutForge(api, ["--forge", "github", .. options], token);

    /// <summary>Runs <c>prune-prereleases --repository</c> for the fake's repository with <paramref name="options"/>, which name the forge or leave it out.</summary>
    public static async Task<CommandRun> RunWithoutForge(FakeGitHubReleasesApi api, string[] options, string? token = Token) =>
        await RepositoryToolInvocation.RunPruning(
            ["prune-prereleases", "--repository", FakeGitHubReleasesApi.Repository, .. options],
            Services(api, token),
            TestContext.Current.CancellationToken);
}
