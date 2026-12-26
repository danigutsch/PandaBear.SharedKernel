using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>status</c>.</summary>
internal static class StatusCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Option<bool> fleet = new("--fleet") { Description = "Check every machine of the encrypted inventory instead of the sources of this machine." };
        Command command = new("status", "Check that the latest snapshot of every declared source is not older than its maximum age.") { root, fleet };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Check(
            parseResult,
            root,
            host,
            new CheckRequest(parseResult.GetValue(fleet)),
            cancellationToken).ConfigureAwait(false));
        return command;
    }
}
