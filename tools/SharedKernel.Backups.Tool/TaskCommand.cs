using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.CommandLine;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds <c>task plan</c> and <c>task apply</c>.</summary>
internal static class TaskCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c>, a relative file, and the default root are resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, BackupsHost host) =>
        new("task", "The scheduled backup task of this Windows machine.")
        {
            Create("plan", "Show how the installed files and the registered task differ from the declaration.", isApply: false, workingDirectory, host),
            Create("apply", "Install the approved files and register the task. Needs an elevated terminal.", isApply: true, workingDirectory, host),
        };

    private static Command Create(string name, string description, bool isApply, string workingDirectory, BackupsHost host)
    {
        RootOption root = new(workingDirectory);
        Option<string?> worker = new("--worker") { Description = "The approved worker to install. Needed with workerSha256 until that version is installed, and refused without it." };
        Option<string?> restic = new("--restic") { Description = "The approved restic to install. Needed until the declared version is installed." };
        Command command = new(name, description) { root, worker, restic };
        command.SetAction(async (parseResult, cancellationToken) => await BackupsCommandLine.Execute(
            parseResult,
            async output =>
            {
                var configuration = await BackupsConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var declaration = configuration.WindowsTask ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no windowsTask section.");
                TaskRequest request = new(
                    declaration, Resolve(workingDirectory, parseResult.GetValue(worker)), Resolve(workingDirectory, parseResult.GetValue(restic)), isApply);
                return await BackupsCommandLine.Report(output, await host.RunTask(request, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            }).ConfigureAwait(false));
        return command;
    }

    private static string? Resolve(string workingDirectory, string? path) => path is null ? null : Path.GetFullPath(path, workingDirectory);
}
