using System.CommandLine;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>token</c> command: mints an installation token narrowed to the named permissions.</summary>
internal static class TokenCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var directory = new DirectoryOption();
        var permissions = new Option<string>("--permissions")
        {
            Description = "The permissions of the token, such as contents=write,pull_requests=write,metadata=read. The token carries only these.",
            HelpName = "name=level,...",
            Required = true,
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
        var command = new Command("token", "Write a short-lived installation token to standard output, or to an owner-only file with --output. It never appears in an argument, a log line, or an error message.")
        {
            directory, permissions, repositories, allRepositories, outputFile,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(directory.Resolve(parseResult, environment), parseResult.GetRequiredValue(permissions), Scope(parseResult.GetValue(repositories), parseResult.GetValue(allRepositories)), OutputPath(parseResult.GetValue(outputFile), environment), environment, output, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static string[]? Scope(string[]? repositories, bool all) => (repositories is { Length: > 0 }, all) switch
    {
        (true, false) => repositories,
        (false, true) => null,
        _ => throw new GitHubAppException("Pass --repository <name> for each repository the token may reach, or --all-repositories for the whole installation, and not both."),
    };

    private static string? OutputPath(string? value, GitHubAppEnvironment environment) => value switch
    {
        null => null,
        _ when string.IsNullOrWhiteSpace(value) => throw new GitHubAppException("--output requires a file path."),
        _ => Path.GetFullPath(value, environment.WorkingDirectory),
    };

    private static async Task<int> Run(CredentialFiles files, string permissions, IReadOnlyList<string>? repositories, string? outputPath, GitHubAppEnvironment environment, TextWriter output, CancellationToken cancellationToken)
    {
        var narrowed = TokenPermissions.Parse(permissions);
        using var identity = files.Load();
        using var client = environment.CreateClient();
        var token = await InstallationToken.Mint(client, identity, narrowed, environment.Time, repositories, cancellationToken).ConfigureAwait(false);
        if (outputPath is null)
        {
            await output.WriteLineAsync(token.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 0;
        }

        TokenFile.Write(outputPath, token);
        await CommandRun.Line(output, $"Wrote the token to {outputPath} with mode 0600.", cancellationToken).ConfigureAwait(false);
        return 0;
    }
}
