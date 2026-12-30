using SharedKernel.Backups.Restic;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Backups.Tool;

/// <summary>What the commands use of the host that runs them.</summary>
internal sealed class BackupsHost
{
    /// <summary>Gets what the checks use.</summary>
    public required BackupHost Checks { get; init; }

    /// <summary>Gets what opens standard input, or returns <see langword="null"/> when it is a terminal.</summary>
    public required Func<Stream?> OpenInput { get; init; }

    /// <summary>Gets what compares or changes the scheduled task.</summary>
    public required Func<TaskRequest, CancellationToken, Task<IReadOnlyList<BackupFinding>>> RunTask { get; init; }

    /// <summary>Gets the longest time that standard input may take to end.</summary>
    public TimeSpan InputLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets what sends a notification, or <see langword="null"/> for the network. Only a test sets it.</summary>
    public HttpMessageHandler? NotificationHandler { get; init; }

    /// <summary>Gets what compares the credential file of the scheduled task with the vault, or writes it when the flag is set.</summary>
    public required Func<WindowsTaskDeclaration, bool, CancellationToken, Task<IReadOnlyList<BackupFinding>>> RunCredentials { get; init; }

    /// <summary>Returns the host that runs this process.</summary>
    public static BackupsHost Current() => new()
    {
        Checks = new BackupHost
        {
            Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Runner = new BoundedProcessRunner(TimeSpan.FromMinutes(30)),
            Sops = static () => ProcessSopsTool.Find(new SystemToolRunner(), PathExecutableResolver.Default),
        },
        OpenInput = static () => Console.IsInputRedirected ? Console.OpenStandardInput() : null,
        RunTask = RunWindowsTask,
        RunCredentials = RunWindowsCredentials,
    };

    /// <summary>Returns the backup worker that comes with this tool, or <see langword="null"/> when the build has none.</summary>
    /// <param name="directory">The directory of the tool.</param>
    public static string? FindWorker(string directory)
    {
        var worker = Path.Join(directory, "worker", "SharedKernel.Backups.Worker.exe");
        return File.Exists(worker) ? worker : null;
    }

    private static async Task<IReadOnlyList<BackupFinding>> RunWindowsTask(TaskRequest request, CancellationToken cancellationToken) =>
        OperatingSystem.IsWindows()
            ? await WindowsBackupTask.Run(
                request.Declaration, new WindowsTaskFiles(request.Worker, FindWorker(AppContext.BaseDirectory), request.Restic), request.IsApply, new BoundedProcessRunner(), TimeProvider.System, cancellationToken).ConfigureAwait(false)
            : throw new InvalidOperationException("This command needs Windows.");

    private static async Task<IReadOnlyList<BackupFinding>> RunWindowsCredentials(WindowsTaskDeclaration declaration, bool apply, CancellationToken cancellationToken) =>
        OperatingSystem.IsWindows()
            ? await WindowsBackupCredentials.Run(declaration, apply, new BoundedProcessRunner(TimeSpan.FromMinutes(1)), cancellationToken).ConfigureAwait(false)
            : throw new InvalidOperationException("This command needs Windows.");
}
