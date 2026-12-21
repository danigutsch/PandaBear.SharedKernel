using System.CommandLine;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the <c>write-run-manifest</c> command of the <c>ci</c> tool.</summary>
internal static class RunManifestCommandLine
{
    /// <summary>Creates the <c>write-run-manifest</c> command.</summary>
    public static Command Create(string workingDirectory)
    {
        var outputOption = RepositoryCommandLine.PathOption("--output", "File that receives the manifest. Replaced if it exists.", "path");
        outputOption.Required = true;
        var workflowOption = new Option<string>("--workflow") { Description = "Workflow name, github.workflow.", HelpName = "name", Required = true };
        var runIdOption = new Option<string>("--run-id") { Description = "Run identifier, github.run_id.", HelpName = "id", Required = true };
        var attemptOption = new Option<int>("--run-attempt") { Description = "Run attempt, github.run_attempt.", HelpName = "number", Required = true };
        var eventOption = new Option<string>("--event") { Description = "Event name, github.event_name.", HelpName = "name", Required = true };
        var shaOption = new Option<string>("--sha") { Description = "Checked commit, github.sha.", HelpName = "object-id", Required = true };
        var pullRequestHeadOption = new Option<string>("--pull-request-head") { Description = "Head commit of the pull request; empty for another event.", HelpName = "object-id" };
        var buildRequiredOption = new Option<string>("--build-required") { Description = "The build_required output of the selection: true or false; anything else, or none, is recorded as unknown.", HelpName = "value" };
        var jobOption = new Option<string[]>("--job")
        {
            Description = "A job and its result as <job>=<result>, such as test-slices=success or needs.test-slices.result. The result is success, failure, cancelled or skipped. Repeat for every job.",
            HelpName = "job=result",
            Required = true,
            AllowMultipleArgumentsPerToken = false,
        };
        jobOption.Validators.Add(result =>
        {
            if (result.GetValue(jobOption)?.Any(static job => job.IndexOf('=', StringComparison.Ordinal) < 1) == true)
            {
                result.AddError("Option '--job' takes <job>=<result>.");
            }
        });
        var command = new Command(
            "write-run-manifest",
            "Write the manifest of a CI run: workflow, run, attempt, event, checked commit, pull request head, and the result of each job the gate depends on.")
        {
            outputOption,
            workflowOption,
            runIdOption,
            attemptOption,
            eventOption,
            shaOption,
            pullRequestHeadOption,
            buildRequiredOption,
            jobOption,
        };
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (_, _) => await CiRunManifest.Write(
                Path.GetFullPath(parseResult.GetRequiredValue(outputOption), workingDirectory),
                new CiRunIdentity(
                    parseResult.GetRequiredValue(workflowOption),
                    parseResult.GetRequiredValue(runIdOption),
                    parseResult.GetRequiredValue(attemptOption),
                    parseResult.GetRequiredValue(eventOption),
                    parseResult.GetRequiredValue(shaOption),
                    parseResult.GetValue(pullRequestHeadOption)),
                CiRunManifest.ParseBuildRequired(parseResult.GetValue(buildRequiredOption)),
                [.. parseResult.GetRequiredValue(jobOption).Select(static job =>
                {
                    var separator = job.IndexOf('=', StringComparison.Ordinal);
                    return new KeyValuePair<string, string>(job[..separator], job[(separator + 1)..]);
                })],
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }
}
