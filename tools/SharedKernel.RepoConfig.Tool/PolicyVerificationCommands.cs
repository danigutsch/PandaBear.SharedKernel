using System.CommandLine;
using SharedKernel.CI;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that check a repository against its declared policies.</summary>
internal static class PolicyVerificationCommands
{
    /// <summary>Creates <c>verify-action-pins</c>.</summary>
    public static Command CreateVerifyActionPinsCommand(RootOption root)
    {
        Option<string> manifest = new("--manifest")
        {
            Description = $"Action pin manifest. Relative to the root; defaults to {GitHubActionPins.DefaultManifestPath}.",
            HelpName = "path",
        };
        Command command = new("verify-action-pins", "Verify that every external uses: reference pins the full commit SHA and version comment that the action pin manifest approves.") { manifest, root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await VerifyActionPins(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(manifest),
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-dependabot</c>.</summary>
    public static Command CreateVerifyDependabotCommand(RootOption root)
    {
        Command command = new("verify-dependabot", "Verify that every Dependabot ignore entry names update-types, so ignored dependencies still receive security updates.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyDependabot(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-msbuild-overrides</c>.</summary>
    public static Command CreateVerifyMsBuildOverridesCommand(RootOption root)
    {
        Command command = new("verify-msbuild-overrides", "Verify that the tracked MSBuild files take package versions from central package management and explain each NoWarn in a comment.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyMsBuildOverrides(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-test-taxonomy</c>.</summary>
    public static Command CreateVerifyTestTaxonomyCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<bool> report = new("--report") { Description = "Report taxonomy findings without failing the command." };
        Option<bool> githubProject = new("--github-project") { Description = "Include read-only GitHub Project metadata verification." };
        Command command = new("verify-test-taxonomy", "Verify the declared SUTs, test types, names, and seam registers of tracked projects.")
        {
            report, githubProject, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await VerifyTestTaxonomy(
            root.GetExistingDirectory(parseResult), parseResult.GetValue(report), parseResult.GetValue(githubProject),
            environment.HttpClient, output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-target-frameworks</c>.</summary>
    public static Command CreateVerifyTargetFrameworksCommand(RootOption root)
    {
        Command command = new("verify-target-frameworks", "Verify that the tracked project files build the target frameworks that the targetFrameworks policy in .config/sharedkernel-repo.json expects.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyTargetFrameworks(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-analyzer-policy</c>.</summary>
    public static Command CreateVerifyAnalyzerPolicyCommand(RootOption root)
    {
        Command command = new("verify-analyzer-policy", "Verify that no tracked file hides the analyzer rules of the analyzerPolicy section in .config/sharedkernel-repo.json: no SuppressMessage, disabled analyzer run, excluded analyzer asset, missing catalog or generated-code disguise.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await VerifyAnalyzerPolicy(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> VerifyActionPins(string rootPath, string? manifestPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var problems = await GitHubActionPins.Verify(rootPath, manifestPath, ct).ConfigureAwait(false);
        VerificationIssue[] issues = [.. problems.Select(static problem => new VerificationIssue(problem.Path, $"Line {problem.Line}: {problem.Message}"))];
        return await VerificationReport.Write(issues, "Action pins match the manifest.", "Action pin verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>Verifies that every Dependabot ignore entry names update-types and returns 0 when they do, otherwise reports issues and returns 1.</summary>
    private static async Task<int> VerifyDependabot(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await DependabotIgnoreVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Dependabot ignore entries leave security updates enabled.", "Dependabot ignore verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that the tracked MSBuild files take package versions from central package management and explain each
    /// NoWarn, and returns 0 when they do, otherwise reports issues and returns 1.
    /// </summary>
    private static async Task<int> VerifyMsBuildOverrides(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await MsBuildOverrideVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "MSBuild files take package versions from central package management and explain each NoWarn.", "MSBuild override verification failed:", output, error, ct).ConfigureAwait(false);
    }

    private static async Task<int> VerifyTestTaxonomy(
        string rootPath, bool report, bool githubProject, HttpClient? httpClient, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await TestTaxonomyVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        var exitCode = await VerificationReport.Write(issues, "Test taxonomy is valid.", "Test taxonomy findings:", output, error, ct).ConfigureAwait(false);
        if (githubProject)
        {
            using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "Project taxonomy verification");
            var projectIssues = await GitHubProjectTaxonomyVerifier.Verify(rootPath, connection, ct).ConfigureAwait(false);
            exitCode |= await VerificationReport.Write(
                projectIssues, "GitHub Project taxonomy is valid.", "GitHub Project taxonomy findings:", output, error, ct).ConfigureAwait(false);
        }

        return report ? 0 : exitCode;
    }

    /// <summary>
    /// Verifies the target frameworks of the tracked project files against the <c>targetFrameworks</c> section of the
    /// consumer configuration.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration is invalid or has no targetFrameworks section.</exception>
    private static async Task<int> VerifyTargetFrameworks(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await TargetFrameworkVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "Target frameworks match the configured policy.", "Target framework verification failed:", output, error, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that no tracked file hides the analyzer rules of the <c>analyzerPolicy</c> section of the consumer configuration.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration is invalid or has no analyzerPolicy section.</exception>
    private static async Task<int> VerifyAnalyzerPolicy(string rootPath, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var issues = await AnalyzerPolicyVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        return await VerificationReport.Write(issues, "No tracked file hides a protected analyzer rule.", "Analyzer policy verification failed:", output, error, ct).ConfigureAwait(false);
    }
}
