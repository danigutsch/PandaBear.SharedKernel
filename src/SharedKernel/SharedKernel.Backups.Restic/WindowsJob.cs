using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>One run of the scheduled backup: checks the approved files and the credentials, creates a missing repository, and backs up.</summary>
/// <param name="files">The installed files.</param>
/// <param name="runner">Runs the short commands of restic.</param>
/// <param name="stream">Runs the backup and writes its output to streams, so that many errors do not end it.</param>
/// <param name="host">The process.</param>
/// <param name="time">The clock of the report.</param>
internal sealed class WindowsJob(
    IWindowsFiles files, IProcessRunner runner, Func<ProcessStartInfo, Stream, Stream, CancellationToken, Task<int>> stream, WorkerHost host, TimeProvider time)
{
    /// <summary>The exit code of a backup that is not complete.</summary>
    public const int Incomplete = 3;

    private const int MissingRepository = 10;
    private const int IncompleteSnapshot = 3;
    private const int MaxSettingsBytes = 1024 * 1024;
    private const int DefaultKeptLogs = 14;

    /// <summary>Runs the backup.</summary>
    /// <param name="settings">The settings, with the digest that the task names.</param>
    /// <param name="cancellationToken">Cancels the backup.</param>
    /// <returns>The exit code and the message, which holds no secret and no output of restic.</returns>
    /// <exception cref="InvalidOperationException">A file is not trusted, or the credentials are for another repository.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public async Task<(int ExitCode, string Message)> Run(ApprovedFile settings, CancellationToken cancellationToken)
    {
        if (!host.IsElevated)
        {
            throw new InvalidOperationException("The backup needs administrator rights for the snapshot of the volume.");
        }

        files.RequireProtected(host.Program);
        var started = time.GetUtcNow();
        var reports = WindowsPath.Join(WindowsPath.Directory(settings.Path), "reports");
        (int ExitCode, string Message, ResticOutput Restic, string? Log) run;
        try
        {
            run = await Execute(settings, reports, started, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException or Win32Exception)
        {
            // WHY: Without this the report of an earlier complete run would stay until it is too old.
            TryRecord(reports, ToolExitCodes.NoResult, exception.Message, started, ResticOutput.None, null);
            throw;
        }

        TryRecord(reports, run.ExitCode, run.Message, started, run.Restic, run.Log);
        return (run.ExitCode, run.Message);
    }

    private async Task<(int ExitCode, string Message, ResticOutput Restic, string? Log)> Execute(
        ApprovedFile settings, string reports, DateTimeOffset started, CancellationToken cancellationToken)
    {
        var job = await ReadSettings(settings, cancellationToken).ConfigureAwait(false);
        if (!files.IsOnFixedDrive(job.Root))
        {
            // WHY: restic reads a network path without a snapshot and does not say so.
            throw new InvalidOperationException("The directory to back up must be on a fixed local drive.");
        }

        using var program = await files.Hold(new ApprovedFile(job.Restic, job.ResticSha256), cancellationToken).ConfigureAwait(false);
        files.PreparePrivateDirectory(TemporaryDirectory(job));
        var credentials = await ReadCredentials(job, cancellationToken).ConfigureAwait(false);
        try
        {
            return await PrepareRepository(job, credentials, cancellationToken).ConfigureAwait(false) is { } problem
                ? (ToolExitCodes.Failed, problem, ResticOutput.None, null)
                : await BackUp(job, credentials, reports, started, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is Win32Exception or TimeoutException or IOException or InvalidOperationException)
        {
            // WHY: Everything was approved before this point, so this is a failed backup and not a refusal.
            return (ToolExitCodes.Failed, "restic did not start or did not end as expected.", ResticOutput.None, null);
        }
    }

    /// <summary>Returns the job of a declaration.</summary>
    public static WindowsJobDocument Job(WindowsTaskDeclaration declaration, ApprovedFile restic) => new(
        1, restic.Path, restic.Sha256, declaration.Repository, declaration.Account, declaration.CredentialFile, declaration.Root, declaration.Excludes ?? [], declaration.ExcludeCloudFiles, declaration.KeptLogs);

    private static InvalidOperationException Invalid() => new("The settings of the job are not the approved ones.");

    /// <summary>Returns the directory for the temporary files of restic, which is as protected as restic itself.</summary>
    private static string TemporaryDirectory(WindowsJobDocument job) => WindowsPath.Join(WindowsPath.Directory(job.Restic), "temp");

    /// <summary>Returns a path as a pattern that matches only itself.</summary>
    private static string Literal(string path) => path.Replace('\\', '/').Replace("[", "[[]", StringComparison.Ordinal);

    private async Task<WindowsJobDocument> ReadSettings(ApprovedFile settings, CancellationToken cancellationToken)
    {
        using var stream = await files.Hold(settings, cancellationToken).ConfigureAwait(false);
        var content = await BoundedReader.ReadToEnd(stream, MaxSettingsBytes, cancellationToken).ConfigureAwait(false);
        if (content is null || !Convert.ToHexString(SHA256.HashData(content)).Equals(settings.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid();
        }

        try
        {
            return JsonSerializer.Deserialize(content, BackupsJsonContext.Default.WindowsJobDocument) is { Version: 1 } job ? job : throw Invalid();
        }
        catch (JsonException)
        {
            throw Invalid();
        }
    }

    private async Task<RepositoryCredentials> ReadCredentials(WindowsJobDocument job, CancellationToken cancellationToken)
    {
        using var stream = files.OpenPrivate(job.CredentialFile);
        var credentials = await RepositoryCredentials.Read(stream, job.CredentialFile, cancellationToken).ConfigureAwait(false);
        return credentials.AccountPassword is not null && credentials.Account == job.Account && credentials.Repository == BackupRules.Endpoint(job.Repository)
            ? credentials
            : throw new InvalidOperationException($"{job.CredentialFile} is for another repository or account than the task.");
    }

    /// <summary>Creates the repository when the server has none, and returns the problem that prevents a backup, or <see langword="null"/>.</summary>
    private async Task<string?> PrepareRepository(WindowsJobDocument job, RepositoryCredentials credentials, CancellationToken cancellationToken)
    {
        string[] probe = ["--no-lock", "cat", "config"];
        var found = await Restic(job, credentials, probe, cancellationToken).ConfigureAwait(false);
        if (found.ExitCode == 0)
        {
            return null;
        }

        if (found.ExitCode != MissingRepository)
        {
            return string.Create(CultureInfo.InvariantCulture, $"restic cannot open the repository and ended with exit code {found.ExitCode}.");
        }

        var created = await Restic(job, credentials, ["init"], cancellationToken).ConfigureAwait(false);
        if (created.ExitCode == 0)
        {
            return null;
        }

        // WHY: Another run can have created the repository since the probe.
        var retried = await Restic(job, credentials, probe, cancellationToken).ConfigureAwait(false);
        return retried.ExitCode == 0
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"restic cannot create the repository and ended with exit code {created.ExitCode}.");
    }

    private async Task<(int ExitCode, string Message, ResticOutput Restic, string? Log)> BackUp(
        WindowsJobDocument job, RepositoryCredentials credentials, string reports, DateTimeOffset started, CancellationToken cancellationToken)
    {
        string[] excludes = [.. job.Excludes, Literal(job.CredentialFile)];
        string[] cloud = job.ExcludeCloudFiles ? ["--exclude-cloud-files"] : [];
        string[] arguments =
        [
            "backup", "--json", "--quiet", "--use-fs-snapshot", "--exclude-caches", .. cloud,
            .. excludes.SelectMany(static exclude => (string[])["--iexclude", exclude]),
            "--", job.Root,
        ];
        var log = WindowsPath.Join(reports, string.Create(CultureInfo.InvariantCulture, $"backup-{started:yyyyMMddTHHmmssfffZ}.log"));
        using MemoryStream output = new();
        var error = files.CreateReport(log);
        await using var errorScope = error.ConfigureAwait(false);
        files.Prune(reports, "backup-*.log", job.KeptLogs ?? DefaultKeptLogs);
        var exitCode = await stream(StartInfo(job, credentials, arguments), output, error, cancellationToken).ConfigureAwait(false);
        var hasDiagnostics = error.Length > 0;
        output.Position = 0;
        error.Position = 0;
        var restic = await ResticOutput.Read(output, error, cancellationToken).ConfigureAwait(false);
        return exitCode switch
        {
            // WHY: restic reports a failed snapshot of the volume only as a diagnostic and then reads the live files.
            0 when hasDiagnostics => (Incomplete, "The backup ended with diagnostics. Check the snapshot of the volume before you rely on it.", restic, log),
            0 => (ToolExitCodes.Success, "The backup is complete.", restic, log),
            IncompleteSnapshot => (Incomplete, "The backup is incomplete, because restic could not read some files.", restic, log),
            _ => (ToolExitCodes.Failed, string.Create(CultureInfo.InvariantCulture, $"The backup failed with exit code {exitCode}."), restic, log),
        };
    }

    private void Record(string reports, int exitCode, string message, DateTimeOffset started, ResticOutput restic, string? log)
    {
        var result = exitCode switch
        {
            ToolExitCodes.Success => "complete",
            Incomplete => "incomplete",
            ToolExitCodes.NoResult => "refused",
            _ => "failed",
        };
        BackupReport report = new(1, result, exitCode, message, started, time.GetUtcNow(), restic.Snapshot, restic.Errors, restic.Kinds, restic.Paths, log);
        using var file = files.CreateReport(WindowsPath.Join(reports, "last-run.json"));
        JsonSerializer.Serialize(file, report, BackupsJsonContext.Default.BackupReport);
    }

    private void TryRecord(string reports, int exitCode, string message, DateTimeOffset started, ResticOutput restic, string? log)
    {
        try
        {
            Record(reports, exitCode, message, started, restic, log);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException or Win32Exception)
        {
            // The result of the run stays the exit code of the task. A report that cannot be written gets too old.
        }
    }

    private async Task<ProcessOutput> Restic(WindowsJobDocument job, RepositoryCredentials credentials, string[] arguments, CancellationToken cancellationToken) =>
        await runner.Run(StartInfo(job, credentials, arguments), null, cancellationToken).ConfigureAwait(false);

    private ProcessStartInfo StartInfo(WindowsJobDocument job, RepositoryCredentials credentials, string[] arguments)
    {
        // WHY: The account can change its own variables without administrator rights, so no value and no cache directory comes from them.
        ProcessStartInfo startInfo = new(job.Restic, ["--no-cache", .. arguments])
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            WorkingDirectory = WindowsPath.Directory(job.Restic),
        };
        var environment = startInfo.Environment;
        environment.Clear();
        environment["PATH"] = host.SystemDirectory;
        environment["SystemRoot"] = WindowsPath.Directory(host.SystemDirectory);
        environment["SystemDrive"] = host.SystemDirectory[..2];
        environment["ProgramData"] = host.ProgramData;
        environment["TEMP"] = TemporaryDirectory(job);
        environment["TMP"] = TemporaryDirectory(job);
        foreach (var (name, value) in credentials.Variables)
        {
            environment[name] = value;
        }

        return startInfo;
    }
}
