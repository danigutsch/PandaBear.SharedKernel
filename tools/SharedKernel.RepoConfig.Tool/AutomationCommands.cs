using System.CommandLine;
using System.Globalization;
using SharedKernel.CI;
using SharedKernel.CommandLine;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the steps of the roadmap maintenance that GitHub Actions runs.</summary>
internal static class AutomationCommands
{
    private static readonly GitHubWorkflowRun Run = new("Roadmap automation");

    /// <summary>Creates <c>automation</c>.</summary>
    public static Command CreateAutomationCommand(RepoConfigCommandLine environment, RootOption root) =>
        new("automation", "Run the integrity-bound roadmap maintenance steps in GitHub Actions.")
        {
            CreateAutomationStep(environment, root, "plan-github", "Create the roadmap maintenance plan.", PlanAutomation),
            CreateAutomationStep(environment, root, "validate-plan", "Revalidate the reviewed plan against live inputs.", ValidateAutomationPlan),
            CreateAutomationStep(environment, root, "apply-plan", "Apply the closure approvals in the reviewed plan.", ApplyAutomationPlan),
            CreateAutomationStep(environment, root, "seal-result", "Seal the changed roadmap paths.", SealAutomationResult),
            CreateAutomationStep(environment, root, "verify-result", "Verify the sealed result.", VerifyAutomationResult),
            CreatePublishResultCommand(environment, root),
        };

    private static Command CreateAutomationStep(
        RepoConfigCommandLine environment,
        RootOption root,
        string name,
        string description,
        Func<RoadmapAutomationService, TextWriter, CancellationToken, Task<int>> step)
    {
        Command command = new(name, description) { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) =>
        {
            using var connection = GitHubConnections.FromGitHubToken(environment.HttpClient, RepoConfigCommandLine.UserAgent, "roadmap automation");
            return await step(CreateAutomationService(parseResult, root, environment, connection), output, ct).ConfigureAwait(false);
        });
        return command;
    }

    private static Command CreatePublishResultCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<bool> force = new("--force")
        {
            Description = "Publish the pull request instead of previewing it. Validation still applies."
        };
        Command command = new("publish-result", "Publish the sealed result as a draft pull request. Previews unless --force is given.") { force, root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) =>
        {
            using var connection = GitHubConnections.FromGitHubToken(environment.HttpClient, RepoConfigCommandLine.UserAgent, "roadmap automation");
            return await PublishAutomationResult(
                CreateAutomationService(parseResult, root, environment, connection),
                parseResult.GetValue(force),
                output,
                ct).ConfigureAwait(false);
        });
        return command;
    }

    private static RoadmapAutomationService CreateAutomationService(
        ParseResult parseResult,
        RootOption root,
        RepoConfigCommandLine environment,
        GitHubConnection connection) =>
        new(root.GetExistingDirectory(parseResult), connection, environment.GitRepository);

    /// <summary>Creates the roadmap automation plan for the current workflow run and publishes its digest, branch name, and base SHA as workflow outputs.</summary>
    /// <exception cref="InvalidOperationException"><c>GITHUB_RUN_ID</c> is not a positive number.</exception>
    private static async Task<int> PlanAutomation(RoadmapAutomationService service, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        var runIdValue = Run.RequireVariable("GITHUB_RUN_ID");
        if (!long.TryParse(runIdValue, NumberStyles.None, CultureInfo.InvariantCulture, out var runId) || runId < 1)
        {
            throw new InvalidOperationException("Roadmap automation requires a positive GITHUB_RUN_ID.");
        }

        var plan = await service.CreatePlan(runId, repository, ct).ConfigureAwait(false);
        await Run.AppendOutput(
            [
                ("plan_digest", plan.PlanDigest),
                ("has_changes", FormatBoolean(plan.HasChanges)),
                ("branch_name", plan.BranchName),
                ("base_sha", plan.BaseSha)
            ],
            ct).ConfigureAwait(false);
        await Run.AppendSummary(
            "Roadmap maintenance plan",
            [
                ("Plan digest", plan.PlanDigest),
                ("Base SHA", plan.BaseSha),
                ("Proposed changes", plan.HasChanges ? "yes" : "no")
            ],
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation plan created.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Validates the roadmap automation plan identified by the plan digest environment variable.</summary>
    private static async Task<int> ValidateAutomationPlan(RoadmapAutomationService service, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        await service.ValidatePlan(
            Run.RequireVariable("ROADMAP_PLAN_DIGEST"),
            repository,
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation plan validated.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Applies the closure approvals of the validated roadmap automation plan.</summary>
    private static async Task<int> ApplyAutomationPlan(RoadmapAutomationService service, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        await service.ApplyPlan(
            Run.RequireVariable("ROADMAP_PLAN_DIGEST"),
            repository,
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation closure approvals applied.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Seals the roadmap automation result for the validated plan and publishes the seal as workflow output.</summary>
    private static async Task<int> SealAutomationResult(RoadmapAutomationService service, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        var seal = await service.SealResult(
            Run.RequireVariable("ROADMAP_PLAN_DIGEST"),
            Run.RequireVariable("ROADMAP_ARTIFACT_DIGEST"),
            repository,
            ct).ConfigureAwait(false);
        await Run.AppendOutput(
            [
                ("result_digest", seal.ResultDigest),
                ("has_changes", FormatBoolean(seal.HasChanges)),
                ("path_count", seal.PathCount.ToString(CultureInfo.InvariantCulture))
            ],
            ct).ConfigureAwait(false);
        await Run.AppendSummary(
            "Roadmap maintenance result",
            [
                ("Result digest", seal.ResultDigest),
                ("Changed paths", seal.PathCount.ToString(CultureInfo.InvariantCulture)),
                ("Changes retained", seal.HasChanges ? "yes" : "no")
            ],
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation result sealed.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Verifies the sealed roadmap automation result for the plan identified by the plan digest environment variable.</summary>
    private static async Task<int> VerifyAutomationResult(RoadmapAutomationService service, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        await service.VerifyResult(
            Run.RequireVariable("ROADMAP_PLAN_DIGEST"),
            Run.RequireVariable("ROADMAP_ARTIFACT_DIGEST"),
            Run.RequireVariable("ROADMAP_RESULT_DIGEST"),
            repository,
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation result verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Publishes the sealed result as a draft pull request when <paramref name="force"/> is set. Otherwise runs the same
    /// validation and prints the repository, base SHA, branch, and changed paths without changing GitHub or local files.
    /// </summary>
    private static async Task<int> PublishAutomationResult(RoadmapAutomationService service, bool force, TextWriter output, CancellationToken ct)
    {
        var repository = Run.RequireVariable("GITHUB_REPOSITORY");
        var planDigest = Run.RequireVariable("ROADMAP_PLAN_DIGEST");
        var artifactDigest = Run.RequireVariable("ROADMAP_ARTIFACT_DIGEST");
        var resultDigest = Run.RequireVariable("ROADMAP_RESULT_DIGEST");
        if (!force)
        {
            var preview = await service.PreviewResult(planDigest, artifactDigest, resultDigest, repository, ct).ConfigureAwait(false);
            await CommandExecution.WriteMessages(
                output,
                [
                    $"preview: roadmap publication would create branch {preview.BranchName} from {preview.BaseSha} in {preview.Repository} and open a draft pull request.",
                    .. preview.Paths.Select(path => $"preview: roadmap publication would change {path}."),
                ],
                ct).ConfigureAwait(false);
            return 0;
        }

        // WHY: Without these files a published pull request would go unreported, so they are required before any write.
        _ = Run.RequireVariable("GITHUB_OUTPUT");
        _ = Run.RequireVariable("GITHUB_STEP_SUMMARY");
        var publication = await service.PublishResult(
            planDigest,
            artifactDigest,
            resultDigest,
            repository,
            ct).ConfigureAwait(false);
        await Run.AppendOutput(
            [
                ("pull_request_url", publication.PullRequestUrl.OriginalString),
                ("publication_commit", publication.CommitSha)
            ],
            ct).ConfigureAwait(false);
        await Run.AppendSummary(
            "Roadmap maintenance publication",
            [
                ("Pull request", publication.PullRequestUrl.OriginalString),
                ("Commit SHA", publication.CommitSha)
            ],
            ct).ConfigureAwait(false);
        await output.WriteLineAsync("Roadmap automation pull request published.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static string FormatBoolean(bool value) => value ? "true" : "false";
}
