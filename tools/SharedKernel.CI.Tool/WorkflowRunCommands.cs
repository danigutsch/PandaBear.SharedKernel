using System.CommandLine;
using System.Globalization;
using SharedKernel.CI.GitHub;
using SharedKernel.CommandLine;
using SharedKernel.GitHub;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands about whole workflow runs: whether the tree of the current one already passed, its manifest, the rerun of a cancelled one, and the rerun of the pull request runs of a commit.</summary>
internal static class WorkflowRunCommands
{
    /// <summary>Adds <c>find-green-tree</c>, <c>write-run-manifest</c>, <c>rerun-cancelled-run</c> and <c>rerun-pull-request-runs</c> to <paramref name="root"/>.</summary>
    public static void Add(RootCommand root, string workingDirectory, CiToolServices services)
    {
        root.Subcommands.Add(GreenTreeCommandLine.Create(workingDirectory, services));
        root.Subcommands.Add(RunManifestCommandLine.Create(workingDirectory));
        root.Subcommands.Add(CreateRerun(services));
        root.Subcommands.Add(CreateRerunPullRequestRuns(services));
    }

    private static Command CreateRerun(CiToolServices services)
    {
        var repositoryOption = new RepositoryOption("GitHub repository that holds the run.") { Required = true };
        var runOption = new Option<string>("--run")
        {
            Description = "ID of the cancelled workflow run, such as github.event.workflow_run.id.",
            HelpName = "id",
            Required = true,
        };
        runOption.Validators.Add(static result =>
        {
            if (!IsRunId(result.GetValueOrDefault<string>()))
            {
                result.AddError("--run requires a workflow run ID: a positive whole number.");
            }
        });
        var command = new Command(
            "rerun-cancelled-run",
            "Rerun a cancelled GitHub pull_request run when it is the newest run of its workflow on the head commit of an open pull request and an older run on that commit was alive when it started. Leaves any other run alone and says why.")
        {
            repositoryOption,
            runOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) =>
            {
                var repository = parseResult.GetRequiredValue(repositoryOption);
                var runId = long.Parse(parseResult.GetRequiredValue(runOption), NumberStyles.None, CultureInfo.InvariantCulture);
                var token = GitHubToken.Find(services.GetEnvironmentVariable)
                    ?? throw new InvalidOperationException($"Set GH_TOKEN or GITHUB_TOKEN to a token that may rerun the workflow runs of {repository} (actions: write); no request was sent.");
                using var runs = new GitHubWorkflowRuns(services.CreateApiHandler(), repository, CiToolServices.UserAgent, token);
                var outcome = await runs.RerunCancelledDuplicate(runId, ct).ConfigureAwait(false);
                var action = outcome.Rerun ? "Reran" : "Did not rerun";
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{action} run {runId}: {outcome.Reason}.").AsMemory(), ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateRerunPullRequestRuns(CiToolServices services)
    {
        var repositoryOption = new RepositoryOption("GitHub repository that holds the runs.") { Required = true };
        var shaOption = new Option<string>("--sha")
        {
            Description = "Head commit of the pull request, such as github.event.pull_request.head.sha.",
            HelpName = "object-id",
            Required = true,
        };
        shaOption.Validators.Add(static result =>
        {
            if (!IsCommitId(result.GetValueOrDefault<string>()))
            {
                result.AddError("--sha requires a full commit ID: 40 lowercase hexadecimal digits.");
            }
        });
        var workflowOption = new Option<string[]>("--workflow")
        {
            Description = "Name of a workflow whose newest pull_request run on the commit is rerun, as its name key spells it. Repeat for every workflow; at least one is required.",
            HelpName = "name",
            AllowMultipleArgumentsPerToken = false,
        };
        workflowOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>()?.Any(string.IsNullOrWhiteSpace) == true)
            {
                result.AddError("--workflow requires the name of a workflow.");
            }
        });
        var command = new Command(
            "rerun-pull-request-runs",
            "Rerun the newest GitHub pull_request run of each named workflow on a commit, so the required checks of the pull request are decided again. Leaves a run that is still in progress alone, and fails when a workflow has no such run.")
        {
            repositoryOption,
            shaOption,
            workflowOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) =>
            {
                var repository = parseResult.GetRequiredValue(repositoryOption);
                var sha = parseResult.GetRequiredValue(shaOption);
                var workflows = parseResult.GetValue(workflowOption) is { Length: > 0 } named
                    ? named
                    : throw new InvalidOperationException("Name at least one workflow with --workflow; no request was sent.");
                var token = GitHubToken.Find(services.GetEnvironmentVariable)
                    ?? throw new InvalidOperationException($"Set GH_TOKEN or GITHUB_TOKEN to a token that may rerun the workflow runs of {repository} (actions: write); no request was sent.");
                using var runs = new GitHubWorkflowRuns(services.CreateApiHandler(), repository, CiToolServices.UserAgent, token);
                var outcomes = await runs.RerunPullRequestRuns(sha, workflows, ct).ConfigureAwait(false);
                foreach (var outcome in outcomes.Where(static outcome => outcome.RunId is not null))
                {
                    await output.WriteLineAsync(Describe(outcome).AsMemory(), ct).ConfigureAwait(false);
                }

                var missing = outcomes.Where(static outcome => outcome.RunId is null).Select(static outcome => outcome.Workflow).ToArray();
                if (missing.Length > 0)
                {
                    throw new InvalidOperationException(
                        $"No pull_request run of the workflows {string.Join(", ", missing)} exists for commit {sha}. Close and reopen the pull request to start them.");
                }
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static string Describe(PullRequestRunOutcome outcome) => outcome.Rerun
        ? string.Create(CultureInfo.InvariantCulture, $"Reran run {outcome.RunId} of {outcome.Workflow}.")
        : string.Create(CultureInfo.InvariantCulture, $"Did not rerun run {outcome.RunId} of {outcome.Workflow}: it is still in progress.");

    private static bool IsCommitId(string? value) =>
        value is { Length: 40 } && value.All(static digit => char.IsAsciiHexDigitLower(digit));

    private static bool IsRunId(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var runId) && runId > 0;
}
