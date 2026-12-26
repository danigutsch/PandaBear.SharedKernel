using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that verify security documents and scan source and Git history for secrets.</summary>
internal static class SecurityCommandLine
{
    /// <summary>Creates <c>security</c> with its <c>baseline</c>, <c>scan</c> and <c>scan-history</c> commands.</summary>
    /// <param name="root">The option that names the repository.</param>
    public static Command Create(RootOption root)
    {
        Command baseline = new("baseline", "Verify repository security document contracts.") { root };
        RepoConfigCommandLine.SetGuardedAction(baseline, async (parseResult, output, error, ct) => await RepositorySecurity.Run(
            root.GetExistingDirectory(parseResult), null, output, error, ct).ConfigureAwait(false));
        Option<string> destination = new("--output")
        {
            Description = "Repository-relative or absolute report directory. Existing reports are preserved.",
            HelpName = "directory",
            Required = true,
            CustomParser = result =>
            {
                var path = result.Tokens.Count == 1 ? result.Tokens[0].Value : null;
                if (string.IsNullOrWhiteSpace(path) || path.Contains('\0', StringComparison.Ordinal))
                {
                    result.AddError("--output requires a report directory path.");
                    return null;
                }

                return path;
            },
        };
        Command scan = new("scan", "Verify the baseline and scan current source with the pinned Gitleaks executable.") { root, destination };
        RepoConfigCommandLine.SetGuardedAction(scan, async (parseResult, output, error, ct) => await RepositorySecurity.Run(
            root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(destination), output, error, ct).ConfigureAwait(false));
        return new Command("security", "Verify security document contracts, scan current source and scan Git history.") { baseline, scan, CreateScanHistory(root) };
    }

    private static Command CreateScanHistory(RootOption root)
    {
        Argument<string[]> selection = new("selection")
        {
            Description = "full, range <base> <head>, or push <before> <after>, with full commit IDs.",
            Arity = ArgumentArity.ZeroOrMore,
        };
        Option<string> configuration = new("--config")
        {
            Description = "Gitleaks configuration file, relative to the Git work tree root or absolute. Gitleaks applies its default rules without it.",
            HelpName = "path",
        };
        Command command = new("scan-history", "Scan fetched history, the commits of a pull request or the commits of a push for secrets with Gitleaks.")
        {
            selection, configuration, root
        };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) =>
        {
            var scanner = SecretHistoryScanner.CreateInstalled(parseResult.GetValue(configuration));
            return await scanner.Run(root.GetExistingDirectory(parseResult), parseResult.GetValue(selection) ?? [], output, error, ct).ConfigureAwait(false);
        });
        return command;
    }
}
