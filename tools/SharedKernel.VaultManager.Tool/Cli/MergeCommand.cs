using System.CommandLine;
using System.CommandLine.Parsing;
using SharedKernel.InputNormalization;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Workflows;

namespace SharedKernel.VaultManager.Tool.Cli;

/// <summary>
/// <c>merge</c>: merges the inputs into one Bitwarden export, password-protected unless <c>--plaintext</c> is given. While
/// a field or a proposed finding needs a decision, it writes no vault, adds pending entries to the decisions file, and
/// exits with <see cref="VaultMerge.DecisionsNeeded"/>.
/// </summary>
internal static class MergeCommand
{
    private const string PreferPrefix = "prefer:";

    /// <summary>Creates the command.</summary>
    /// <param name="environment">Password prompts, terminal state, and clock.</param>
    /// <returns>The command.</returns>
    public static Command Create(VaultEnvironment environment)
    {
        Argument<string[]> inputs = CommandSymbols.Inputs();
        Option<string> output = CommandSymbols.FilePath(new Option<string>("--output", "-o")
        {
            Description = "File to write the merged vault to. It must not be an input; an existing file is replaced only with --force.",
            HelpName = "file",
            Required = true,
        });
        Option<string> decisions = CommandSymbols.FilePath(new Option<string>("--decisions")
        {
            Description = "Decisions file to read. When fields or findings need a decision, it is created or updated with pending entries to edit.",
            HelpName = "file",
        });
        Option<string> policy = CreatePolicy();
        var plaintext = new Option<bool>("--plaintext")
        {
            Description = "Write unencrypted Bitwarden JSON instead of a password-protected export. Delete the file after the import.",
        };
        Option<string> report = CommandSymbols.Report();
        var force = new Option<bool>("--force") { Description = "Replace an existing output file." };
        Option<string> brief = CommandSymbols.FilePath(new Option<string>("--brief")
        {
            Description = "Write the brief: a JSON file without secret values that lists what needs a decision, for an agent that proposes decisions. An existing brief is replaced; any other existing file and an input never are. With --agent-decisions, the brief the agent read, which the merge checks instead of writing.",
            HelpName = "file",
        });
        Option<string> agentDecisions = CommandSymbols.FilePath(new Option<string>("--agent-decisions")
        {
            Description = "Decisions file that an agent wrote from the brief given with --brief. It may only take a member's value for a field the brief lets an agent decide and accept or reject the findings the brief lists; the decisions file wins on the same field or finding.",
            HelpName = "file",
        });
        var command = new Command("merge", "Merge the inputs into one Bitwarden export, protected by a password unless --plaintext is given.")
        {
            inputs,
            output,
            decisions,
            policy,
            plaintext,
            report,
            force,
            brief,
            agentDecisions,
        };
        command.Validators.Add(result => ValidatePreferredInput(result, inputs, policy));
        command.Validators.Add(result =>
        {
            if (result.GetResult(agentDecisions) is not null && result.GetResult(brief) is null)
            {
                result.AddError("--agent-decisions needs --brief <file>: the brief the agent read.");
            }
        });
        CommandAction.Set(command, environment, (parseResult, prompts, ct) => VaultMerge.Run(
            new MergeArguments(
                parseResult.GetRequiredValue(inputs),
                parseResult.GetRequiredValue(output),
                parseResult.GetValue(decisions),
                ParsePolicy(parseResult.GetRequiredValue(policy))!,
                parseResult.GetValue(plaintext),
                parseResult.GetValue(report),
                parseResult.GetValue(force),
                parseResult.GetValue(brief),
                parseResult.GetValue(agentDecisions)),
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            prompts,
            ct));
        return command;
    }

    private static Option<string> CreatePolicy()
    {
        var policy = new Option<string>("--policy")
        {
            Description = "How conflicting values are resolved: newest takes the most recently modified value, ask leaves every conflict to the decisions file, and prefer:<input file name> takes the value of that input.",
            HelpName = "newest|ask|prefer:<input file name>",
            DefaultValueFactory = static _ => "newest",
        };
        policy.Validators.Add(static result =>
        {
            string value = result.GetValueOrDefault<string>();
            if (ParsePolicy(value) is null)
            {
                result.AddError(PrintableText.OneLine($"--policy takes newest, ask, or prefer:<input file name>, not '{value}'."));
            }
        });
        return policy;
    }

    private static MergePolicy? ParsePolicy(string value)
    {
        if (string.Equals(value, "newest", StringComparison.Ordinal))
        {
            return new MergePolicy();
        }

        if (string.Equals(value, "ask", StringComparison.Ordinal))
        {
            return new MergePolicy(MergePolicyKind.Ask);
        }

        if (value.StartsWith(PreferPrefix, StringComparison.Ordinal) && value.Length > PreferPrefix.Length)
        {
            return new MergePolicy(MergePolicyKind.PreferSource, value[PreferPrefix.Length..]);
        }

        return null;
    }

    // The preferred source is matched against the file name each item was read from, so it must name exactly one input.
    // The inputs are read from their tokens, because reading a value that failed to parse throws.
    private static void ValidatePreferredInput(CommandResult result, Argument<string[]> inputs, Option<string> policy)
    {
        if (ParsePolicy(result.GetValue(policy) ?? string.Empty) is not { Kind: MergePolicyKind.PreferSource, PreferredSourceFile: { } preferred })
        {
            return;
        }

        string[] names = [.. (result.GetResult(inputs)?.Tokens ?? []).Select(token => Path.GetFileName(token.Value))];
        int matches = names.Count(name => string.Equals(name, preferred, StringComparison.Ordinal));
        if (matches == 0)
        {
            result.AddError(PrintableText.OneLine($"--policy prefer:{preferred} names no input file. Input file names: {string.Join(", ", names)}."));
        }
        else if (matches > 1)
        {
            result.AddError(PrintableText.OneLine($"--policy prefer:{preferred} names several input files. Give each input a different file name."));
        }
    }
}
