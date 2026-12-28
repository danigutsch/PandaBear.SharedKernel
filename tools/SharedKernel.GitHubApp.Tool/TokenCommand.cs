using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>token</c> command: mints an installation token narrowed to the named permissions.</summary>
internal static class TokenCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var directory = new DirectoryOption(hasAlternative: false);
        var permissions = new Option<string>("--permissions")
        {
            Description = "The permissions of the token, such as contents=write,pull_requests=write,metadata=read. The token carries only these. Required without --config.",
            HelpName = "name=level,...",
        };
        var repositories = new Option<string[]>("--repository")
        {
            Description = "A repository name (without the owner) that the token may reach. Repeat the option for each repository.",
            HelpName = "name",
            AllowMultipleArgumentsPerToken = false,
        };
        var allRepositories = new Option<bool>("--all-repositories")
        {
            Description = "Let the token reach every repository of the installation. Pass this or --repository, never both.",
        };
        var outputFile = new Option<string>("--output")
        {
            Description = "Write the token to this file with mode 0600, replacing it in one step, instead of to standard output.",
            HelpName = "file",
        };
        var config = new Option<string>("--config")
        {
            Description = "Read the repositories, the permissions and the token file from this JSON file, instead of from --permissions, --repository, --all-repositories and --output. The token file must be in an owner-only directory of its own under the home directory, with no symbolic link in its path.",
            HelpName = "file",
        };
        var refuseUnder = new Option<string[]>("--refuse-under")
        {
            Description = "With --config: a directory that the token file must not be under, such as one that a sandbox hides from the reader of the token. Repeat the option for each directory.",
            HelpName = "dir",
            AllowMultipleArgumentsPerToken = false,
        };
        var command = new Command("token", "Write a short-lived installation token to standard output, or to an owner-only file with --output or --config. It never appears in an argument, a log line, or an error message.")
        {
            directory, permissions, repositories, allRepositories, outputFile, config, refuseUnder,
        };
        var options = new TokenOptions(directory, permissions, repositories, allRepositories, outputFile, config, refuseUnder);
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(parseResult, options, environment, output, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static string[]? Scope(string[]? repositories, bool all) => (repositories is { Length: > 0 }, all) switch
    {
        (true, false) => repositories,
        (false, true) => null,
        _ => throw CommandRun.Invalid("Pass --repository <name> for each repository the token may reach, or --all-repositories for the whole installation, and not both."),
    };

    private static string FullPath(string? value, string option, GitHubAppEnvironment environment) => string.IsNullOrWhiteSpace(value)
        ? throw CommandRun.Invalid($"{option} requires a {(option == "--refuse-under" ? "directory" : "file")} path.")
        : HomePath.Resolve(value, environment);

    private static TokenRequest FromOptions(ParseResult parseResult, TokenOptions options, GitHubAppEnvironment environment)
    {
        if (parseResult.GetValue(options.RefuseUnder) is { Length: > 0 })
        {
            throw CommandRun.Invalid("--refuse-under judges the token file of --config: pass --config with it.");
        }

        var permissions = parseResult.GetValue(options.Permissions) ?? throw CommandRun.Invalid("Pass --permissions <name=level,...>, or --config <file>.");
        var scope = Scope(parseResult.GetValue(options.Repositories), parseResult.GetValue(options.AllRepositories));
        var output = parseResult.GetResult(options.Output) is null ? null : FullPath(parseResult.GetValue(options.Output), "--output", environment);
        return new TokenRequest(TokenPermissions.Parse(permissions), scope, output, IsGuarded: false);
    }

    private static async Task<TokenRequest> FromSettings(string file, ParseResult parseResult, TokenOptions options, GitHubAppEnvironment environment, CancellationToken cancellationToken)
    {
        if (new Option[] { options.Permissions, options.Repositories, options.AllRepositories, options.Output }.Any(option => parseResult.GetResult(option) is { Implicit: false }))
        {
            throw CommandRun.Invalid("--config replaces --permissions, --repository, --all-repositories and --output: pass none of them with it.");
        }

        string[] refused =
        [
            .. (parseResult.GetValue(options.RefuseUnder) ?? []).Select(directory => FullPath(directory, "--refuse-under", environment)),
            options.Directory.Resolve(parseResult, environment).Directory,
        ];
        var settings = await TokenSettings.Read(FullPath(file, "--config", environment), cancellationToken).ConfigureAwait(false);
        return new TokenRequest(settings.Permissions, settings.Repositories, TokenFilePath.Resolve(settings.TokenFile, environment.HomeDirectory, refused), IsGuarded: true);
    }

    private static async Task<int> Run(ParseResult parseResult, TokenOptions options, GitHubAppEnvironment environment, TextWriter output, CancellationToken cancellationToken)
    {
        var request = parseResult.GetResult(options.Config) is null
            ? FromOptions(parseResult, options, environment)
            : await FromSettings(parseResult.GetValue(options.Config)!, parseResult, options, environment, cancellationToken).ConfigureAwait(false);
        if (request is { IsGuarded: true, OutputPath: { } guarded })
        {
            TokenFilePath.Prepare(guarded, environment.HomeDirectory);
        }

        using var identity = await CredentialDirectory.Load(options.Directory.Resolve(parseResult, environment), environment.HomeDirectory, parseResult.InvocationConfiguration.Error, cancellationToken).ConfigureAwait(false);
        using var client = environment.CreateClient();
        var token = await InstallationToken.Mint(client, identity, request.Permissions, environment.Time, request.Repositories, cancellationToken).ConfigureAwait(false);
        if (request.OutputPath is not { } path)
        {
            await output.WriteLineAsync(token.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (request.IsGuarded)
        {
            TokenFilePath.RequireNoLink(path, environment.HomeDirectory);
        }

        TokenFile.Write(path, token);
        if (request.IsGuarded)
        {
            TokenFilePath.RequireHolds(path, environment.HomeDirectory, token);
        }

        await CommandRun.Line(output, $"Wrote the token to {path} with mode 0600.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private sealed record TokenOptions(DirectoryOption Directory, Option<string> Permissions, Option<string[]> Repositories, Option<bool> AllRepositories, Option<string> Output, Option<string> Config, Option<string[]> RefuseUnder);

    private sealed record TokenRequest(IReadOnlyDictionary<string, string> Permissions, IReadOnlyList<string>? Repositories, string? OutputPath, bool IsGuarded);
}
