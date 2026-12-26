using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation units</c> command.</summary>
internal static class UnitsCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("units", "Enable and start the declared systemd user units, and reload the user manager."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");
            var declaration = WorkstationCommandLine.Required(request.Configuration.UserUnits, "userUnits");
            UserUnitsStep step = new(declaration, request.Apply ? host.Changer : host.Observer);
            return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        });
}
