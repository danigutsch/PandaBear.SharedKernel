using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>One run of the scheduled backup: checks the approved files and the credentials, creates a missing repository, and backs up.</summary>
/// <param name="files">The installed files.</param>
/// <param name="runner">Runs restic.</param>
/// <param name="isElevated">Whether the process has administrator rights, which the snapshot of the volume needs.</param>
internal sealed class WindowsJob(IWindowsFiles files, IProcessRunner runner, bool isElevated)
{
    /// <summary>The exit code of a backup that is not complete.</summary>
    public const int Incomplete = 3;

    private const int MissingRepository = 10;
    private const int IncompleteSnapshot = 3;
    private const int MaxSettingsBytes = 1024 * 1024;

    private static readonly string[] InheritedVariables = ["SystemRoot", "SystemDrive", "TEMP", "TMP", "ProgramData", "USERPROFILE", "LOCALAPPDATA"];

    /// <summary>Runs the backup.</summary>
    /// <param name="settings">The settings, with the digest that the task names.</param>
    /// <param name="cancellationToken">Cancels the backup.</param>
    /// <returns>The exit code and the message, which holds no secret and no output of restic.</returns>
    /// <exception cref="InvalidOperationException">A file is not trusted, or the credentials are for another repository.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public async Task<(int ExitCode, string Message)> Run(ApprovedFile settings, CancellationToken cancellationToken)
    {
        if (!isElevated)
        {
            throw new InvalidOperationException("The backup needs administrator rights for the snapshot of the volume.");
        }

        var job = await ReadSettings(settings, cancellationToken).ConfigureAwait(false);
        if (!files.IsOnLocalDrive(job.Root))
        {
            // WHY: restic reads a network path without a snapshot and does not say so.
            throw new InvalidOperationException("The directory to back up must be on a local drive.");
        }

        using var program = await files.Hold(new ApprovedFile(job.Restic, job.ResticSha256), cancellationToken).ConfigureAwait(false);
        var credentials = await ReadCredentials(job, cancellationToken).ConfigureAwait(false);
        return await PrepareRepository(job, credentials, cancellationToken).ConfigureAwait(false) is { } problem
            ? (ToolExitCodes.NoResult, problem)
            : await BackUp(job, credentials, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the job of a declaration.</summary>
    public static WindowsJobDocument Job(WindowsTaskDeclaration declaration, ApprovedFile restic) => new(
        1, restic.Path, restic.Sha256, declaration.Repository, declaration.Account, declaration.CredentialFile, declaration.Root, declaration.Excludes ?? []);

    private static InvalidOperationException Invalid() => new("The settings of the job are not the approved ones.");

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
        string[] probe = ["--no-lock", "--no-cache", "cat", "config"];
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

    private async Task<(int ExitCode, string Message)> BackUp(WindowsJobDocument job, RepositoryCredentials credentials, CancellationToken cancellationToken)
    {
        string[] excludes = [.. job.Excludes, Literal(job.CredentialFile)];
        string[] arguments =
        [
            "backup", "--quiet", "--use-fs-snapshot", "--exclude-caches",
            .. excludes.SelectMany(static exclude => (string[])["--iexclude", exclude]),
            "--", job.Root,
        ];
        var output = await Restic(job, credentials, arguments, cancellationToken).ConfigureAwait(false);
        return output.ExitCode switch
        {
            // WHY: restic reports a failed snapshot of the volume only as a diagnostic and then reads the live files.
            0 when !string.IsNullOrWhiteSpace(output.StandardError) => (Incomplete, "The backup ended with diagnostics. Check the snapshot of the volume before you rely on it."),
            0 => (ToolExitCodes.Success, "The backup is complete."),
            IncompleteSnapshot => (Incomplete, "The backup is incomplete, because restic could not read some files."),
            _ => (ToolExitCodes.NoResult, string.Create(CultureInfo.InvariantCulture, $"The backup failed with exit code {output.ExitCode}.")),
        };
    }

    private async Task<ProcessOutput> Restic(WindowsJobDocument job, RepositoryCredentials credentials, string[] arguments, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(job.Restic, arguments) { UseShellExecute = false, RedirectStandardInput = true, WorkingDirectory = WindowsPath.Directory(job.Restic) };
        startInfo.Environment.Clear();
        foreach (var name in InheritedVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                startInfo.Environment[name] = value;
            }
        }

        startInfo.Environment["PATH"] = Environment.SystemDirectory;
        foreach (var (name, value) in credentials.Variables)
        {
            startInfo.Environment[name] = value;
        }

        return await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
    }
}
