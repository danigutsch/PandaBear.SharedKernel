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
    /// <param name="worker">The approved worker to install, or <see langword="null"/> when it is installed. It needs a declared digest.</param>
    /// <param name="bundledWorker">The worker that comes with the tool, which is used without a declared digest, or <see langword="null"/>.</param>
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
        WindowsTaskDeclaration declaration, string? worker, string? bundledWorker, string? restic, bool apply, IProcessRunner runner, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(time);
        (declaration, worker) = await ChooseWorker(declaration, worker, bundledWorker, cancellationToken).ConfigureAwait(false);
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("The current account has no security identifier.");
        var plan = Plan(
            declaration, worker, restic, sid.Value, identity.Name, new TaskSchedulerStore(declaration.Name, sid.Value, identity.Name, runner), WindowsFiles.For(sid));
        return await plan.Run(time.GetLocalNow().DateTime, apply, Environment.IsPrivilegedProcess, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Chooses the worker to install. Only the worker that comes with the tool needs no declared digest: the digest of the package covers it.
    /// A file that the command line names never approves itself.
    /// </summary>
    /// <exception cref="InvalidOperationException">A named worker has no declared digest, or the tool has no worker.</exception>
    /// <exception cref="IOException">The worker cannot be read.</exception>
    internal static async Task<(WindowsTaskDeclaration Declaration, string? Worker)> ChooseWorker(
        WindowsTaskDeclaration declaration, string? worker, string? bundledWorker, CancellationToken cancellationToken)
    {
        if (declaration.WorkerSha256 is not null)
        {
            return (declaration, worker);
        }

        if (worker is not null)
        {
            throw new InvalidOperationException("--worker needs the digest of that file as workerSha256 in the declaration.");
        }

        return (declaration with { WorkerSha256 = await ApprovedSource.Digest(bundledWorker, cancellationToken).ConfigureAwait(false) }, bundledWorker);
    }

    /// <summary>Builds the plan of a declaration for an account.</summary>
    /// <exception cref="InvalidOperationException">The declaration has no digest of the worker.</exception>
    internal static TaskPlan Plan(
        WindowsTaskDeclaration declaration, string? worker, string? restic, string sid, string userName, ITaskStore store, IWindowsFiles files)
    {
        var program = ApprovedFile.In(declaration.Directory, "restic", declaration.ResticSha256, ".exe");
        var workerFile = ApprovedFile.In(declaration.Directory, TaskDefinition.WorkerName, declaration.WorkerSha256 ?? throw new InvalidOperationException("The worker has no digest."), ".exe");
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
