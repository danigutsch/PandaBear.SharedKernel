using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The declared task for the current account. A task of the same name that is not recognized as this backup is never changed, and nothing is
/// installed that does not have its declared digest.
/// </summary>
public static class WindowsBackupTask
{
    /// <summary>Compares the installed files and the registered task with the declaration, or changes them.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="worker">The approved worker to install, or <see langword="null"/> when it is installed.</param>
    /// <param name="restic">The approved restic to install, or <see langword="null"/> when it is installed.</param>
    /// <param name="apply">Whether to change what differs, which needs administrator rights.</param>
    /// <param name="runner">Runs Windows PowerShell.</param>
    /// <param name="time">The clock with the local time zone.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A finding for each difference, or one for the result.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A file, its access rules, or the registered task is not trusted, or Task Scheduler failed.</exception>
    [SupportedOSPlatform("windows")]
    public static async Task<IReadOnlyList<BackupFinding>> Run(
        WindowsTaskDeclaration declaration, string? worker, string? restic, bool apply, IProcessRunner runner, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(time);
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("The current account has no security identifier.");
        var plan = Plan(
            declaration, worker, restic, sid.Value, identity.Name, new TaskSchedulerStore(declaration.Name, sid.Value, identity.Name, runner), WindowsFiles.For(sid));
        return await plan.Run(time.GetLocalNow().DateTime, apply, Environment.IsPrivilegedProcess, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the plan of a declaration for an account.</summary>
    internal static TaskPlan Plan(
        WindowsTaskDeclaration declaration, string? worker, string? restic, string sid, string userName, ITaskStore store, IWindowsFiles files)
    {
        var program = ApprovedFile.In(declaration.Directory, "restic", declaration.ResticSha256, ".exe");
        var workerFile = ApprovedFile.In(declaration.Directory, TaskDefinition.WorkerName, declaration.WorkerSha256, ".exe");
        var settings = JsonSerializer.SerializeToUtf8Bytes(WindowsJobSettings.Create(declaration, program), BackupsJsonContext.Default.WindowsJobDocument);
        var settingsFile = ApprovedFile.In(declaration.Directory, "job", Convert.ToHexString(SHA256.HashData(settings)), ".json");
        return new TaskPlan(
            new TaskDefinition(declaration, sid, userName, workerFile, settingsFile),
            store,
            files,
            [
                (program, async token => await ApprovedSource.Read(restic, "--restic", program.Sha256, token).ConfigureAwait(false)),
                (workerFile, async token => await ReadWorker(worker, workerFile.Sha256, token).ConfigureAwait(false)),
                (settingsFile, _ => Task.FromResult(settings)),
            ]);
    }

    private static async Task<byte[]> ReadWorker(string? path, string sha256, CancellationToken cancellationToken)
    {
        var content = await ApprovedSource.Read(path, "--worker", sha256, cancellationToken).ConfigureAwait(false);
        return WorkerImage.IsWorker(content)
            ? content
            : throw new InvalidOperationException($"{path} is not the backup worker published with NativeAOT for Windows x64.");
    }
}
