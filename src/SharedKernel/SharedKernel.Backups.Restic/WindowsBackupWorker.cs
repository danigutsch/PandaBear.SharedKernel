using System.ComponentModel;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>The program that the scheduled task runs.</summary>
public static class WindowsBackupWorker
{
    private const long MaxSummaryBytes = 16 * 1024 * 1024;
    private const long MaxLogBytes = 256 * 1024 * 1024;
    private static readonly TimeSpan Limit = TimeSpan.FromHours(72);

    /// <summary>Runs the backup that the arguments of the task name.</summary>
    /// <param name="arguments">The arguments: <c>run --settings PATH --sha256 DIGEST</c>, or <c>--identity</c>.</param>
    /// <param name="output">Receives the result.</param>
    /// <param name="error">Receives the reason of a refusal.</param>
    /// <param name="cancellationToken">Cancels the backup.</param>
    /// <returns>0 for a complete backup, 1 for a failed one, 2 for a refusal before restic starts, and 3 for an incomplete backup.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static async Task<int> Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await Run(arguments, OperatingSystem.IsWindows() ? CreateJob : null, output, error, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs the backup with a job that can be replaced.</summary>
    internal static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<WindowsJob>? createJob, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (arguments is ["--identity"])
        {
            await output.WriteLineAsync(Encoding.ASCII.GetString(WorkerImage.Identity).AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        try
        {
            if (arguments is not ["run", "--settings", var path, "--sha256", var digest] || !WindowsPath.IsAbsolute(path) || !BackupRules.IsSha256(digest))
            {
                throw new InvalidOperationException("Usage: run --settings PATH --sha256 DIGEST. The scheduled task passes these arguments.");
            }

            var job = createJob?.Invoke() ?? throw new InvalidOperationException("The backup worker needs Windows.");
            var (exitCode, message) = await job.Run(new ApprovedFile(path, digest), cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return exitCode;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            await error.WriteLineAsync(exception.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException or Win32Exception)
        {
            await error.WriteLineAsync("The owner or the access rules of a file cannot be read.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }

        return ToolExitCodes.NoResult;
    }

    [SupportedOSPlatform("windows")]
    private static WindowsJob CreateJob()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("The current account has no security identifier.");
        var runner = new BoundedProcessRunner(Limit);
        return new WindowsJob(
            WindowsFiles.For(sid),
            runner,
            async (startInfo, output, error, token) =>
                await runner.RunToStreams(startInfo, ReadOnlyMemory<byte>.Empty, output, MaxSummaryBytes, error, MaxLogBytes, token).ConfigureAwait(false),
            new WorkerHost(
                Environment.ProcessPath ?? string.Empty,
                Environment.SystemDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.IsPrivilegedProcess),
            TimeProvider.System);
    }
}
