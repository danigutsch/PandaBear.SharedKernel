using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>The log and the report that one run of the scheduled backup leaves in <c>reports</c>, next to the settings of the job.</summary>
/// <param name="files">The installed files.</param>
/// <param name="time">The clock of the report.</param>
/// <param name="settings">The settings of the job.</param>
internal sealed class WindowsJobReports(IWindowsFiles files, TimeProvider time, ApprovedFile settings)
{
    private const int DefaultKeptLogs = 14;

    private readonly string _directory = WindowsPath.Join(WindowsPath.Directory(settings.Path), "reports");
    private readonly DateTimeOffset _started = time.GetUtcNow();

    /// <summary>Creates the log for the error output of restic and removes the oldest logs.</summary>
    /// <param name="keptLogs">How many logs are kept, or <see langword="null"/> for the default.</param>
    /// <returns>The open log and its path.</returns>
    public (Stream Stream, string Path) CreateLog(int? keptLogs)
    {
        var path = WindowsPath.Join(_directory, string.Create(CultureInfo.InvariantCulture, $"backup-{_started:yyyyMMddTHHmmssfffZ}.log"));
        var stream = files.CreateReport(path);
        try
        {
            files.Prune(_directory, "backup-*.log", keptLogs ?? DefaultKeptLogs);
            return (stream, path);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Writes how the run ended. A report that cannot be written changes nothing else.</summary>
    /// <param name="exitCode">The exit code of the worker.</param>
    /// <param name="message">The message of the worker.</param>
    /// <param name="restic">What restic reported.</param>
    /// <param name="log">The path of the log, when restic ran the backup.</param>
    public void TryRecord(int exitCode, string message, ResticOutput restic, string? log)
    {
        try
        {
            Record(exitCode, message, restic, log);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException or Win32Exception)
        {
            // The result of the run stays the exit code of the task. A report that cannot be written gets too old.
        }
    }

    private void Record(int exitCode, string message, ResticOutput restic, string? log)
    {
        var result = exitCode switch
        {
            ToolExitCodes.Success => "complete",
            WindowsJob.Incomplete => "incomplete",
            ToolExitCodes.NoResult => "refused",
            _ => "failed",
        };
        BackupReport report = new(1, result, exitCode, message, _started, time.GetUtcNow(), restic.Snapshot, restic.Errors, restic.Kinds, restic.Paths, log);
        using var file = files.CreateReport(WindowsPath.Join(_directory, "last-run.json"));
        JsonSerializer.Serialize(file, report, BackupsJsonContext.Default.BackupReport);
    }
}
