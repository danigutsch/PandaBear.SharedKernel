using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Repositories;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands with which a person signs the commits of an agent and manages signing keys.</summary>
internal static class SigningCommandLine
{
    /// <summary>Creates <c>signing</c> with its commands.</summary>
    internal static Command Create(RepoConfigToolEnvironment environment, RootOption root) =>
        new("signing", "Sign the commits of an agent with your own key, and manage signing keys.")
        {
            CreateSignHeadCommand(root),
            CreateSignBranchCommand(root),
            CreateCreateKeyCommand(environment),
            CreateVerifyKeyCommand(environment),
            CreateImportWebFlowKeyCommand(environment),
        };

    private static Command CreateSignHeadCommand(RootOption root)
    {
        Option<bool> force = new("--force") { Description = "Add the signed commit. Without it, sign-head only previews." };
        Command command = new("sign-head", "Add an empty commit with your signature on top of an unsigned HEAD.") { force, root };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await CommitSigner.SignHead(
            root.GetExistingDirectory(parseResult), parseResult.GetValue(force), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateSignBranchCommand(RootOption root)
    {
        Option<string> baseRevision = new("--base")
        {
            Description = "Revision that the branch starts from.",
            HelpName = "revision",
            DefaultValueFactory = static _ => "origin/main",
        };
        Option<bool> force = new("--force") { Description = "Sign and push the commit. Without it, sign-branch only previews. No option replaces an unreviewed remote commit." };
        Command command = new("sign-branch", "Replace the commits of the checked-out branch with one commit with your signature and push it with a lease.")
        {
            baseRevision, force, root
        };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await CommitSigner.SignBranch(
            root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(baseRevision), parseResult.GetValue(force), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateCreateKeyCommand(RepoConfigToolEnvironment environment)
    {
        var path = CreatePathOption("--path", "Path of the private key. The public key gets the same path with .pub.");
        Option<string> comment = new("--comment")
        {
            Description = "Comment of the public key.",
            HelpName = "text",
            DefaultValueFactory = static _ => SigningKeyProvisioner.DefaultComment,
        };
        Command command = new("create-key", "Create an SSH signing key without a passphrase for an agent, or check the one that exists.") { path, comment };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await SigningKeyProvisioner.Create(
            Resolve(environment, parseResult.GetRequiredValue(path)), parseResult.GetRequiredValue(comment), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateVerifyKeyCommand(RepoConfigToolEnvironment environment)
    {
        Option<string> account = new("--account") { Required = true, Description = "GitHub account whose public signing keys are read.", HelpName = "name" };
        var publicKey = CreatePathOption("--public-key", "Path of the OpenSSH public key.");
        Command command = new("verify-key", "Verify that a GitHub account lists an SSH key as a signing key.") { account, publicKey };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) =>
        {
            using var owned = environment.HttpClient is null ? GitHubConnections.CreateAnonymousClient() : null;
            return await GitHubSigningKeyVerifier.Run(environment.HttpClient ?? owned!, parseResult.GetRequiredValue(account),
                Resolve(environment, parseResult.GetRequiredValue(publicKey)), output, error, ct).ConfigureAwait(false);
        });
        return command;
    }

    private static Command CreateImportWebFlowKeyCommand(RepoConfigToolEnvironment environment)
    {
        var file = CreatePathOption("--file", "Path of the key file, such as a reviewed copy of https://github.com/web-flow.gpg.");
        Option<bool> force = new("--force") { Description = "Import the key when it is missing. Without it, import-web-flow-key only previews." };
        Command command = new("import-web-flow-key", "Import the key that GitHub signs website commits with into your GPG keyring, after a check of its full fingerprint.")
        {
            file, force
        };
        RepoConfigCommandLine.SetGuardedAction(command, async (parseResult, output, error, ct) => await GitHubWebFlowKey.Import(
            Resolve(environment, parseResult.GetRequiredValue(file)), parseResult.GetValue(force), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string> CreatePathOption(string name, string description)
    {
        Option<string> option = new(name) { Required = true, Description = description, HelpName = "path" };
        option.Validators.Add(result =>
        {
            if (result.Tokens is [var token] && (string.IsNullOrWhiteSpace(token.Value) || token.Value.Contains('\0', StringComparison.Ordinal)))
            {
                result.AddError($"{name} requires a path.");
            }
        });
        return option;
    }

    private static string Resolve(RepoConfigToolEnvironment environment, string path) => Path.GetFullPath(path, environment.WorkingDirectory);
}
