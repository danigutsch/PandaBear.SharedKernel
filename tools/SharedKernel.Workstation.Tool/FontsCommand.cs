using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation fonts</c> command.</summary>
internal static class FontsCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("fonts", "Register the declared fonts of the home directory for your account on Windows."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            return await StepCommand.Run(request.Steps(host).Fonts(), request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        });
}
