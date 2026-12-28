using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>status</c> command: reports whether the credentials exist, are private, and parse, or whether a token file is safe and fresh.</summary>
internal static class StatusCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var directory = new DirectoryOption(hasAlternative: true);
        var tokenFile = new TokenFileOption();
        var maxAge = new MaxAgeOption();
        var command = new Command("status", "Report whether the credential files exist, their modes, whether a symbolic link is or leads to the directory, and whether the key and settings parse. With --token-file, report instead whether that file exists, is the owner's alone, is reached through no symbolic link, and is newer than --max-age, without reading it. Exits 1 on a problem.")
        {
            directory, tokenFile, maxAge,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(
            parseResult,
            async output => await Run(Inspect(parseResult, environment, directory, tokenFile, maxAge), output, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static IReadOnlyList<CredentialFinding> Inspect(ParseResult parseResult, GitHubAppEnvironment environment, DirectoryOption directory, TokenFileOption tokenFile, MaxAgeOption maxAge)
    {
        var age = parseResult.GetValue(maxAge);
        return tokenFile.Resolve(parseResult, environment, directory) switch
        {
            { } path => TokenFilePath.Inspect(path, environment.HomeDirectory, age, environment.Time.GetUtcNow()),
            null when age is not null => throw CommandRun.Invalid("--max-age judges a token file: pass --token-file with it."),
            null => CredentialDirectory.Inspect(directory.Resolve(parseResult, environment), environment.HomeDirectory),
        };
    }

    private static async Task<int> Run(IReadOnlyList<CredentialFinding> findings, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var finding in findings)
        {
            await CommandRun.Line(output, (finding.IsProblem ? "problem: " : "ok: ") + finding.Message, cancellationToken).ConfigureAwait(false);
        }

        return findings.Any(static finding => finding.IsProblem) ? ToolExitCodes.Failed : 0;
    }
}
