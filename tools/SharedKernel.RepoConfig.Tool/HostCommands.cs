using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.DevContainers;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that run checks and containers on the host.</summary>
internal static class HostCommands
{
    private static readonly string[] VerbosityLevels =
        ["q", "quiet", "m", "minimal", "n", "normal", "d", "detailed", "diag", "diagnostic"];

    /// <summary>Creates <c>check-tracked</c>.</summary>
    public static Command CreateTrackedCheckCommand(RootOption root)
    {
        Option<string> configuration = new("--config")
        {
            Description = "Path to the check configuration relative to the Git work tree root.",
            HelpName = "path",
            DefaultValueFactory = static _ => TrackedCheckRunner.ConfigurationPath,
        };
        Option<string> baseCommit = new("--base")
        {
            Description = "Run only the lanes whose inputs changed between this commit and HEAD. An empty value runs every lane.",
            HelpName = "commit",
        };
        Option<bool> strict = new("--strict") { Description = "Fail when a lane's tooling is unavailable." };
        Option<bool> isolated = new("--isolated")
        {
            Description = "Check the commit in a scratch checkout: apply the baseline there, fail when it differs, and start each lane with a reduced environment.",
        };
        Command command = new("check-tracked", "Run configured check lanes on nonempty tracked file selections.") { configuration, baseCommit, strict, isolated, root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => parseResult.GetValue(isolated)
            ? await TrackedCheckRunner.RunIsolated(root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(configuration), parseResult.GetValue(baseCommit),
                parseResult.GetValue(strict), output, error, ct).ConfigureAwait(false)
            : await TrackedCheckRunner.Run(root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(configuration), parseResult.GetValue(baseCommit),
                parseResult.GetValue(strict), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-podman-dns</c>.</summary>
    public static Command CreateVerifyPodmanDnsCommand(RepoConfigCommandLine environment)
    {
        Option<string> verbosity = new("--verbosity")
        {
            Description = "Output detail: q[uiet], m[inimal], n[ormal], d[etailed], or diag[nostic]. Quiet prints nothing when the state is healthy.",
            HelpName = "level",
            DefaultValueFactory = _ => "normal",
        };
        verbosity.AcceptOnlyFromAmong(VerbosityLevels);
        Command command = new("verify-podman-dns", "Check rootless Podman aardvark-dns state without changing it.") { verbosity };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await PodmanDnsPreflight.Run(
            environment.PodmanHost ?? PodmanDnsHost.Current(),
            parseResult.GetRequiredValue(verbosity) is "q" or "quiet",
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>verify-devcontainer</c>.</summary>
    public static Command CreateVerifyDevcontainerCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<string[]> commands = new("--exec")
        {
            Description = "Command to run with bash -lc inside the started container. Repeat to run several in order.",
            HelpName = "command",
        };
        commands.Validators.Add(result =>
        {
            if (result.Tokens.Any(static token => string.IsNullOrWhiteSpace(token.Value) || token.Value.Contains('\0', StringComparison.Ordinal)))
            {
                result.AddError("--exec requires a command.");
            }
        });
        DirectoryOption logDirectory = new("--log-directory", workingDirectory: null)
        {
            Description = $"Directory that receives the logs and metadata.txt. Relative to the root. Defaults to {DevcontainerVerification.DefaultLogDirectory}.",
            HelpName = "directory",
        };
        Option<bool> keepContainer = new("--keep-container")
        {
            Description = "Keep the started container instead of removing it."
        };
        var cli = CreatePathOption(
            "--devcontainer-cli",
            $"Dev Container CLI to run. Relative to the root. Without it, the pinned CLI is bootstrapped under {DevcontainerVerification.ToolsDirectory} on Linux x64.");
        Command command = new("verify-devcontainer", "Start the repository dev container, run commands inside it, and remove it.")
        {
            commands, logDirectory, keepContainer, cli, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) =>
        {
            var rootPath = root.GetExistingDirectory(parseResult);
            var cliPath = parseResult.GetValue(cli);
            return await DevcontainerVerification.Run(
                new DevcontainerVerificationOptions(
                    rootPath,
                    parseResult.GetValue(commands) ?? [],
                    Path.GetFullPath(parseResult.GetValue(logDirectory) ?? DevcontainerVerification.DefaultLogDirectory, rootPath),
                    parseResult.GetValue(keepContainer),
                    cliPath is null ? null : Path.GetFullPath(cliPath, rootPath)),
                environment.DevcontainerHost ?? DevcontainerHost.Current(),
                output,
                ct).ConfigureAwait(false);
        });
        return command;
    }

    private static FileOption CreatePathOption(string name, string description) => new(name, workingDirectory: null) { Description = description };
}
