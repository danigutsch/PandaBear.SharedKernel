using System.CommandLine;
using System.Globalization;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>init</c> command: stores the credentials of a GitHub App with owner-only modes.</summary>
internal static class InitCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var appId = new PositiveIdOption("--app-id", "The id of the GitHub App. Give this or --client-id.");
        var clientId = new ClientIdOption();
        var installationId = new PositiveIdOption("--installation-id", "The id of the installation of the App. Without it, GitHub is asked for the only installation.");
        var privateKey = new Option<string>("--private-key") { Description = "The .pem file that GitHub offered when the App's private key was generated.", HelpName = "pem", Required = true };
        var directory = new DirectoryOption(hasAlternative: false);
        var move = new Option<bool>("--move") { Description = "Delete the source key file after the credentials are written." };
        var force = new Option<bool>("--force") { Description = "Write the files and replace existing ones. Without it, init only previews." };
        var command = new Command("init", "Validate the key and the ids, then store them in a 0700 directory as 0600 files. A preview unless --force is given.")
        {
            appId, clientId, installationId, privateKey, directory, move, force,
        };
        command.Validators.Add(result =>
        {
            if (result.GetResult(appId) is null == result.GetResult(clientId) is null)
            {
                result.AddError("Give either --app-id or --client-id.");
            }
        });
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, environment, new InitOptions(appId, clientId, installationId, privateKey, directory, move, force), output, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(ParseResult parseResult, GitHubAppEnvironment environment, InitOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var files = options.Directory.Resolve(parseResult, environment);
        if (TokenFilePath.LinkedComponent(files.Directory, environment.HomeDirectory) is { } linked)
        {
            throw CommandRun.Invalid($"The directory '{files.Directory}' is refused: '{linked}' is a symbolic link. Name the directory that it leads to.");
        }

        var source = HomePath.Resolve(parseResult.GetRequiredValue(options.PrivateKey), environment);
        var move = parseResult.GetValue(options.Move);
        if (move && string.Equals(source, files.KeyPath, StringComparison.Ordinal))
        {
            throw CommandRun.Invalid("--move would delete the key it wrote: the source key file is the destination.");
        }

        var pem = CredentialFiles.ReadKeyFile(source);
        var credentials = await Identify(parseResult, environment, options, pem, output, cancellationToken).ConfigureAwait(false);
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

    /// <summary>Returns the ids of the options, or asks GitHub for the missing ones and prints what it found.</summary>
    private static async Task<AppCredentials> Identify(ParseResult parseResult, GitHubAppEnvironment environment, InitOptions options, string pem, TextWriter output, CancellationToken cancellationToken)
    {
        var appId = parseResult.GetValue(options.AppId);
        var clientId = parseResult.GetValue(options.ClientId);
        var installationId = parseResult.GetValue(options.InstallationId);
        if (clientId is null && installationId > 0)
        {
            return new AppCredentials(appId, installationId);
        }

        using var client = environment.CreateClient();
        var found = await AppInstallation.Find(
            client, clientId ?? appId.ToString(CultureInfo.InvariantCulture), pem, installationId > 0 ? installationId : null, environment.Time, cancellationToken).ConfigureAwait(false);
        await CommandRun.Line(output, string.Create(CultureInfo.InvariantCulture, $"use App {found.AppId}, installation {found.InstallationId}"), cancellationToken).ConfigureAwait(false);
        return found;
    }

    private sealed record InitOptions(PositiveIdOption AppId, ClientIdOption ClientId, PositiveIdOption InstallationId, Option<string> PrivateKey, DirectoryOption Directory, Option<bool> Move, Option<bool> Force);
}
