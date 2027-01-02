using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Documentation;
using SharedKernel.Forge;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that extract the projects of one cluster into a repository and check its record.</summary>
internal static class ExtractionCommands
{
    private const string AllowancesDirectory = ".config/code-metrics/allowances/";

    /// <summary>Creates <c>extract-cluster</c>.</summary>
    public static Command CreateExtract(string workingDirectory, RootOption root)
    {
        var cluster = new Option<string>("--cluster") { Description = "Declared cluster whose projects and their test projects are kept.", HelpName = "name", Required = true };
        var source = new RepositoryOption("Repository that was cloned. The record names it, and an issue reference such as #N in a commit message becomes owner/name#N.") { Required = true };
        var config = new Option<string>("--config")
        {
            Description = "Documentation generator configuration that declares the clusters. Relative to the root.",
            HelpName = "path",
            DefaultValueFactory = static _ => "docs/architecture/generated-diagrams.json",
        };
        var path = new Option<string[]>("--path")
        {
            Description = "Further tracked file, or directory with a / at its end, to keep; repeat to keep several. Relative to the root.",
            HelpName = "path",
        };
        var mailmap = new FileOption("--mailmap", workingDirectory) { Description = "File in the gitmailmap format that replaces names and addresses of authors, committers and taggers. Keep it outside the clone." };
        var force = new Option<bool>("--force") { Description = "Rewrite the clone. Without it the command only lists what it would keep." };
        var command = new Command(
            "extract-cluster",
            "Reduce a fresh clone to the projects of one cluster with their history, and record where it came from in provenance/. Previews unless --force is given.")
        {
            cluster,
            source,
            config,
            path,
            mailmap,
            force,
            root,
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
        {
            var directory = root.GetExistingDirectory(parseResult);
            var name = parseResult.GetRequiredValue(cluster);
            var owned = ProjectClusterDirectories.Read(directory, parseResult.GetRequiredValue(config), name);
            var extraction = new RepositoryExtraction();
            var allowances = owned.Directories.Select(static project => AllowancesDirectory + project).Where(allowance => Directory.Exists(Path.Combine(directory, allowance)));
            var plan = await extraction.Plan(directory, [.. owned.Directories, .. allowances, .. parseResult.GetValue(path) ?? []], ct).ConfigureAwait(false);
            await CommandExecution.WriteMessages(error, owned.UnplacedTests.Except(plan.Paths, StringComparer.Ordinal).Select(static test => $"{test} follows no project; name it with --path to keep it."), ct).ConfigureAwait(false);
            await CommandExecution.WriteMessages(error, plan.ReusedPaths.Select(static reused => $"{reused} is or was also the name of another file, so the history of the file that moved away from it starts at its move."), ct).ConfigureAwait(false);
            if (!parseResult.GetValue(force))
            {
                string header = $"Extracting {name} from {plan.SourceRevision} would keep the following; --force rewrites the clone:";
                await CommandExecution.WriteMessages(output, [header, .. plan.Paths.Select(static kept => "  " + kept), .. plan.EarlierPaths.Select(static kept => "  " + kept + " (earlier name)")], ct).ConfigureAwait(false);
                return 0;
            }

            var record = await extraction.Run(directory, name, parseResult.GetRequiredValue(source), plan, parseResult.GetValue(mailmap), ct).ConfigureAwait(false);
            await CommandExecution.WriteMessages(
                output, [$"Extracted {name}: {record.SourceRevision} became {record.FilteredRevision}. Commit provenance/."], ct).ConfigureAwait(false);
            return 0;
        });
        return command;
    }

    /// <summary>Creates <c>verify-extraction</c>.</summary>
    public static Command CreateVerify(RootOption root)
    {
        var command = new Command("verify-extraction", "Check the record in provenance/ of an extracted repository against its files and history.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
        {
            var problems = await new RepositoryExtraction().Verify(root.GetExistingDirectory(parseResult), ct).ConfigureAwait(false);
            await CommandExecution.WriteMessages(
                problems.Count == 0 ? output : error, problems.Count == 0 ? ["The extraction record holds."] : problems, ct).ConfigureAwait(false);
            return problems.Count == 0 ? 0 : 1;
        });
        return command;
    }
}
