using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>init</c> command: stores the credentials of a GitHub App with owner-only modes.</summary>
internal static class InitCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var appId = new PositiveIdOption("--app-id", "The id of the GitHub App.");
        var installationId = new PositiveIdOption("--installation-id", "The id of the installation of the App.");
        var privateKey = new Option<string>("--private-key") { Description = "The .pem file that GitHub offered when the App's private key was generated.", HelpName = "pem", Required = true };
        var directory = new DirectoryOption();
        var move = new Option<bool>("--move") { Description = "Delete the source key file after the credentials are written." };
        var force = new Option<bool>("--force") { Description = "Write the files and replace existing ones. Without it, init only previews." };
        var command = new Command("init", "Validate the key and the ids, then store them in a 0700 directory as 0600 files. A preview unless --force is given.")
        {
            appId, installationId, privateKey, directory, move, force,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new InitOptions(appId, installationId, privateKey, directory, move, force), output, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, InitOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var files = options.Directory.Resolve(parseResult, environment);
        var source = Path.GetFullPath(parseResult.GetRequiredValue(options.PrivateKey), environment.WorkingDirectory);
        var move = parseResult.GetValue(options.Move);
        if (move && string.Equals(source, files.KeyPath, StringComparison.Ordinal))
        {
            throw new GitHubAppException("--move would delete the key it wrote: the source key file is the destination.");
        }

        var credentials = new AppCredentials(parseResult.GetValue(options.AppId), parseResult.GetValue(options.InstallationId));
        var pem = CredentialFiles.ReadKeyFile(source);
        var force = parseResult.GetValue(options.Force);
        var plan = files.Plan(credentials, pem, force);
        if (force)
        {
            files.Install(credentials, pem, overwrite: true);
        }

        foreach (var line in plan)
        {
            await CommandRun.Line(output, line, cancellationToken).ConfigureAwait(false);
        }

        if (!force)
        {
            await CommandRun.Line(output, "Preview only; nothing was written. Pass --force to write.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (move)
        {
            File.Delete(source);
            await CommandRun.Line(output, "remove " + source, cancellationToken).ConfigureAwait(false);
        }

        await CommandRun.Line(output, "Wrote the credentials.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private sealed record InitOptions(PositiveIdOption AppId, PositiveIdOption InstallationId, Option<string> PrivateKey, DirectoryOption Directory, Option<bool> Move, Option<bool> Force);
}
