using System.CommandLine;

namespace SharedKernel.CI.Tool;

internal static partial class RepositoryCommandLine
{
    private static class WorkflowLintCommand
    {
        public static Command Create(string workingDirectory, CiMachine machine)
        {
            var rootOption = CreateRootOption(workingDirectory);
            var baseOption = new Option<string>("--base") { Description = "Full Git object ID for the base of the comparison.", HelpName = "object-id" };
            var headOption = new Option<string>("--head") { Description = "Full Git object ID for the proposed head.", HelpName = "object-id" };
            var actionlintOption = PathOption("--actionlint", "Actionlint executable name or path relative to the root. Defaults to actionlint on PATH.", "executable");
            actionlintOption.DefaultValueFactory = static _ => "actionlint";
            var workflowsOption = PathOption("--workflows", "Workflow directory relative to the root. Defaults to .github/workflows.", "directory");
            var reportOption = PathOption("--report", "Optional JSON evidence path relative to the root.", "path");
            var noLintOption = new Option<bool>("--no-lint") { Description = "Verify the job image and action pins only; Actionlint does not start." };
            var command = new Command(
                "verify-workflows",
                "Verify that every job image is a literal with tag and digest and every Forgejo action is pinned to a commit, then lint workflows changed between two Git revisions, or the full workspace when no comparison is verified.")
            {
                rootOption,
                baseOption,
                headOption,
                actionlintOption,
                workflowsOption,
                reportOption,
                noLintOption,
            };
            command.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (output, _) =>
                {
                    var root = rootOption.GetExistingDirectory(parseResult);
                    var workflows = parseResult.GetValue(workflowsOption);
                    await VerifyPins(root, workflows, output, ct).ConfigureAwait(false);
                    if (parseResult.GetValue(noLintOption))
                    {
                        return;
                    }

                    await (workflows is null ? new WorkflowLint(machine) : new WorkflowLint(machine, workflows)).Run(
                        root,
                        parseResult.GetValue(baseOption),
                        parseResult.GetValue(headOption),
                        parseResult.GetRequiredValue(actionlintOption),
                        parseResult.GetValue(reportOption),
                        output,
                        ct).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false));
            return command;
        }

        private static async Task VerifyPins(string root, string? workflows, TextWriter output, CancellationToken ct)
        {
            var result = await WorkflowPins.Verify(root, workflows, ct).ConfigureAwait(false);
            if (result.Problems.Count != 0)
            {
                throw new InvalidOperationException(string.Join('\n', [.. result.Problems, $"{result.Problems.Count} workflow pin {(result.Problems.Count == 1 ? "problem" : "problems")}."]));
            }

            await output.WriteLineAsync($"Verified the job image and action pins of {result.Files} workflow {(result.Files == 1 ? "file" : "files")}.".AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
