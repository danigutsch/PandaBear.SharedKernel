using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation home-files</c> command.</summary>
internal static class HomeFilesCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        AssetsOption assets = new(workingDirectory);
        Command command = new("home-files", "Make the declared files and links of the home directory match the repository. Removes nothing.");
        return StepCommand.Create(command, workingDirectory, [assets], async (request, cancellationToken) =>
        {
            var declaration = WorkstationCommandLine.Required(request.Configuration.HomeFiles, "homeFiles");
            HomeFilesStep step = new(declaration, assets.GetDirectory(request), WorkstationCommandLine.Home(host));
            var exitCode = await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
            foreach (var note in step.Notes)
            {
                await WorkstationCommandLine.WriteLines(request.Error, $"{step.Name}: note: {note}").ConfigureAwait(false);
            }

            return exitCode;
        });
    }
}
