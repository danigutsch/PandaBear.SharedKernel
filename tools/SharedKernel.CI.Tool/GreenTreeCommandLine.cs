using System.CommandLine;
using System.Text.RegularExpressions;
using SharedKernel.CI.Forgejo;
using SharedKernel.Forge;
using SharedKernel.Forgejo;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the <c>find-green-tree</c> command of the <c>ci</c> tool.</summary>
internal static partial class GreenTreeCommandLine
{
    /// <summary>Creates the <c>find-green-tree</c> command.</summary>
    public static Command Create(string workingDirectory, CiToolServices services)
    {
        var forgeOption = new ForgeOption("Address of the Forgejo instance, such as https://codeberg.org, that hosts --repository. Its token comes from FORGEJO_TOKEN; without one the statuses are read anonymously.", ForgeKind.Forgejo) { Required = true };
        var repositoryOption = new RepositoryOption("Forgejo repository that holds the commit statuses.") { Required = true };
        var eventOption = new Option<string>("--event") { Description = "Event name that started the run. Only push can skip.", HelpName = "name", Required = true };
        var shaOption = new Option<string>("--sha") { Description = "Full Git object ID of the pushed commit, which the checkout must be at.", HelpName = "object-id", Required = true };
        shaOption.Validators.Add(static result =>
        {
            if (!ObjectId().IsMatch(result.GetValueOrDefault<string>() ?? string.Empty))
            {
                result.AddError("--sha requires a full Git object ID.");
            }
        });
        var contextOption = CreateContextOption("--context", "Status context that must have succeeded, such as \"check / test (pull_request)\".");
        var contextPrefixOption = CreateContextOption("--context-prefix", "Start of the status contexts that must all have succeeded, such as \"check / test (\" for every event of the job.");
        var githubOutputOption = RepositoryCommandLine.PathOption("--github-output", "Actions output file that receives skip and reason. Relative to the root.", "path");
        var rootOption = RepositoryCommandLine.CreateRootOption(workingDirectory);
        var command = new Command(
            "find-green-tree",
            "Decide whether the job of a push can be skipped because a parent with the same Git tree has a green status for the same check on Forgejo. Every doubt runs the job and exits 0.")
        {
            forgeOption,
            repositoryOption,
            eventOption,
            shaOption,
            contextOption,
            contextPrefixOption,
            githubOutputOption,
            rootOption,
        };
        command.Validators.Add(result =>
        {
            if (result.GetResult(contextOption) is null == result.GetResult(contextPrefixOption) is null)
            {
                result.AddError("Pass one of --context and --context-prefix.");
            }
        });
        command.SetAction(async (parseResult, ct) => await RepositoryCommandLine.Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var prefix = parseResult.GetValue(contextPrefixOption);
                using var statuses = new ForgejoCommitStatuses(
                    services.CreateApiHandler(),
                    parseResult.GetRequiredValue(forgeOption).Server,
                    parseResult.GetRequiredValue(repositoryOption),
                    CiToolServices.UserAgent,
                    ForgejoToken.Find(services.GetEnvironmentVariable));
                var decision = await GreenTreeFinder.Find(
                    new GreenTreeRequest(
                        root,
                        parseResult.GetRequiredValue(eventOption),
                        parseResult.GetRequiredValue(shaOption),
                        prefix ?? parseResult.GetRequiredValue(contextOption),
                        ContextIsPrefix: prefix is not null),
                    services.Machine,
                    statuses.Read,
                    ct).ConfigureAwait(false);
                if (parseResult.GetValue(githubOutputOption) is { } githubOutput)
                {
                    await new ForgejoActionsOutputs(Path.GetFullPath(githubOutput, root))
                        .Write([new("skip", decision.Skip ? "true" : "false"), new("reason", decision.Reason)], ct).ConfigureAwait(false);
                }

                await output.WriteLineAsync(((decision.Skip ? "skip: " : "run: ") + decision.Reason).AsMemory(), ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string> CreateContextOption(string name, string description)
    {
        var option = new Option<string>(name) { Description = description, HelpName = "context" };

        // WHY: An empty prefix matches every context, which a missing shell variable should not select.
        option.Validators.Add(static result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()))
            {
                result.AddError($"{result.Option.Name} requires a value.");
            }
        });
        return option;
    }

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectId();
}
