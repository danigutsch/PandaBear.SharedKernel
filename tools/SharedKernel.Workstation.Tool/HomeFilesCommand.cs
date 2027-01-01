using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation home-files</c> command.</summary>
internal static class HomeFilesCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        DirectoryOption assets = new("--assets", workingDirectory) { Description = "Directory that the sources are below. Defaults to the repository root." };
        Command command = new("home-files", "Make the declared files and links of the home directory match the repository. Removes nothing.");
        return StepCommand.Create(command, workingDirectory, [assets], async (configuration, request, ct) =>
        {
            var step = request.Steps(configuration, host).HomeFiles(request.ParseResult.GetValue(assets));
            var exitCode = await StepCommand.Run(step, request, mayElevate: false, ct).ConfigureAwait(false);
            await StepCommand.WriteNotes(step.Name, step.Notes, request).ConfigureAwait(false);
            return exitCode;
        },

        // WHY: An elevated process writes into the home directory of an administrator, so there the configuration is always checked.
        maySkipAccessCheck: !host.IsElevated);
    }
}
