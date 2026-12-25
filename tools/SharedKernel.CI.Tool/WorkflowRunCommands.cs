using System.CommandLine;
using System.Globalization;
using SharedKernel.CI.GitHub;
using SharedKernel.CommandLine;
using SharedKernel.GitHub;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the commands about whole workflow runs: whether the tree of the current one already passed, its manifest, and the rerun of a cancelled one.</summary>
internal static class WorkflowRunCommands
{
    /// <summary>Adds <c>find-green-tree</c>, <c>write-run-manifest</c> and <c>rerun-cancelled-run</c> to <paramref name="root"/>.</summary>
    public static void Add(RootCommand root, string workingDirectory, CiToolServices services)
    {
        root.Subcommands.Add(GreenTreeCommandLine.Create(workingDirectory, services));
        root.Subcommands.Add(RunManifestCommandLine.Create(workingDirectory));
        root.Subcommands.Add(CreateRerun(services));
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

    private static bool IsRunId(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var runId) && runId > 0;
}
