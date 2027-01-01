using System.CommandLine;
using SharedKernel.Backups.Restic;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Backups.Tool;

/// <summary>Builds the <c>backups</c> command tree over what the commands take from the machine, so that tests can replace it.</summary>
internal sealed class BackupsCommandLine
{
    /// <summary>Gets what the checks use.</summary>
    public BackupHost Checks { get; init; } = new()
    {
        Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Runner = new BoundedProcessRunner(TimeSpan.FromMinutes(30)),
        Sops = static () => ProcessSopsTool.Find(new SystemToolRunner(), PathExecutableResolver.Default),
    };

    /// <summary>Gets what opens standard input, or returns <see langword="null"/> when it is a terminal.</summary>
    public Func<Stream?> OpenInput { get; init; } = ProtectedInput.OpenRedirected;

    /// <summary>Gets what compares the scheduled task with its declaration and the approved files, or changes it when the flag is set.</summary>
    public Func<WindowsTaskDeclaration, WindowsTaskFiles, bool, CancellationToken, Task<IReadOnlyList<BackupFinding>>> RunTask { get; init; } = RunWindowsTask;

    /// <summary>Gets the longest time that standard input may take to end.</summary>
    public TimeSpan InputLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets what sends a notification, or <see langword="null"/> for the network. Only a test sets it.</summary>
    public HttpMessageHandler? NotificationHandler { get; init; }

    /// <summary>Gets what compares the credential file of the scheduled task with the vault, or writes it when the flag is set.</summary>
    public Func<WindowsTaskDeclaration, bool, CancellationToken, Task<IReadOnlyList<BackupFinding>>> RunCredentials { get; init; } = RunWindowsCredentials;

    /// <summary>Returns the backup worker that comes with this tool, or <see langword="null"/> when the build has none.</summary>
    /// <param name="directory">The directory of the tool.</param>
    public static string? FindWorker(string directory)
    {
        var worker = Path.Join(directory, "worker", "SharedKernel.Backups.Worker.exe");
        return File.Exists(worker) ? worker : null;
    }

    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that a relative <c>--root</c> and the default root are resolved from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workingDirectory"/> is <see langword="null"/>.</exception>
    public RootCommand Create(string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        RootCommand root = new("Checks the restic backups that .config/sharedkernel-backups.json declares. Only task apply and credentials apply change this machine.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(StatusCommand.Create(workingDirectory, this));
        root.Subcommands.Add(RestoreProofCommand.Create(workingDirectory, this));
        root.Subcommands.Add(CatalogCommand.Create(workingDirectory, this));
        root.Subcommands.Add(TaskCommand.Create(workingDirectory, this));
        root.Subcommands.Add(ReportCommand.Create(workingDirectory, this));
        root.Subcommands.Add(CredentialsCommand.Create(workingDirectory, this));
        return root;
    }

    private static async Task<IReadOnlyList<BackupFinding>> RunWindowsTask(WindowsTaskDeclaration declaration, WindowsTaskFiles files, bool apply, CancellationToken ct) =>
        OperatingSystem.IsWindows()
            ? await WindowsBackupTask.Run(declaration, files, apply, new BoundedProcessRunner(), TimeProvider.System, ct).ConfigureAwait(false)
            : throw new InvalidOperationException("This command needs Windows.");

    private static async Task<IReadOnlyList<BackupFinding>> RunWindowsCredentials(WindowsTaskDeclaration declaration, bool apply, CancellationToken ct) =>
        OperatingSystem.IsWindows()
            ? await WindowsBackupCredentials.Run(declaration, apply, new BoundedProcessRunner(TimeSpan.FromMinutes(1)), ct).ConfigureAwait(false)
            : throw new InvalidOperationException("This command needs Windows.");
}
