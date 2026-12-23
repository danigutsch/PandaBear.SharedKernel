using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>The <c>status</c> command: reports whether the credentials exist, are private, and parse.</summary>
internal static class StatusCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(GitHubAppEnvironment environment)
    {
        var directory = new DirectoryOption();
        var command = new Command("status", "Report whether the credential files exist, their modes, and whether the key and settings parse. Exits 1 on a problem, including a mode wider than 0600 for a file or 0700 for the directory.")
        {
            directory,
        };
        command.SetAction(async (parseResult, cancellationToken) => await CommandRun.Execute(parseResult, async output => await Run(directory.Resolve(parseResult, environment), output, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(CredentialFiles files, TextWriter output, CancellationToken cancellationToken)
    {
        var findings = files.Inspect();
        foreach (var finding in findings)
        {
            await CommandRun.Line(output, (finding.IsProblem ? "problem: " : "ok: ") + finding.Message, cancellationToken).ConfigureAwait(false);
        }

        return findings.Any(static finding => finding.IsProblem) ? ToolExitCodes.Failed : 0;
    }
}
