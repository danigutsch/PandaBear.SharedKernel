namespace SharedKernel.CI.Tool.Tests;

/// <summary>Builds the command line of <c>write-run-manifest</c> for a pull request run.</summary>
internal static class ManifestArguments
{
    /// <summary>Builds the arguments.</summary>
    /// <param name="sha">The checked commit.</param>
    /// <param name="buildRequired">The build selection output.</param>
    /// <param name="pullRequestHead">The pull request head, or an empty text.</param>
    /// <param name="jobs">The <c>job=result</c> pairs.</param>
    /// <returns>The arguments after the tool name.</returns>
    public static string[] Create(string sha, string buildRequired, string pullRequestHead, params string[] jobs) =>
    [
        "write-run-manifest",
        "--output", "TestResults/ci-manifest.json",
        "--workflow", "CI",
        "--run-id", "123456",
        "--run-attempt", "2",
        "--event", "pull_request",
        "--sha", sha,
        "--pull-request-head", pullRequestHead,
        "--build-required", buildRequired,
        .. jobs.SelectMany(static job => new[] { "--job", job }),
    ];
}
