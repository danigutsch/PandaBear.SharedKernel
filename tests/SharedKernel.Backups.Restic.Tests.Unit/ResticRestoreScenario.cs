using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>
/// The Windows job with the real restic, a directory to back up, and a repository in a throwaway directory. The repository is local instead of the
/// declared server, and the backup reads the live files, because a snapshot of the volume needs administrator rights.
/// </summary>
internal sealed class ResticRestoreScenario : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly BoundedProcessRunner _runner = new(TimeSpan.FromMinutes(1));
    private readonly FakeWindowsFiles _files = new();
    private readonly WindowsTaskDeclaration _declaration;
    private readonly ApprovedFile _restic;

    /// <summary>Creates a job that leaves out what these patterns match.</summary>
    public ResticRestoreScenario(params string[] excludes)
    {
        var installation = Directory.CreateDirectory(Path.Join(_directory.Path, "installation"));
        installation.CreateSubdirectory("temp");
        var program = File.ReadAllBytes(ResticProgram.Find()!);
        _restic = ApprovedFile.In(installation.FullName, "restic", Convert.ToHexString(SHA256.HashData(program)), ".exe");
        File.WriteAllBytes(_restic.Path, program);
        _files.Installed[_restic.Path] = program;
        var root = Path.Join(_directory.Path, "home");
        _declaration = WindowsTaskScenario.Declare() with
        {
            Directory = installation.FullName,
            ResticSha256 = _restic.Sha256,
            Root = root,
            CredentialFile = Path.Join(root, "restic.env"),
            Excludes = excludes,
            ExcludeCloudFiles = true,
        };
        var credentials = $"RESTIC_REPOSITORY=rest:{_declaration.Repository}\r\nRESTIC_REST_USERNAME={_declaration.Account}\r\nRESTIC_REST_PASSWORD=account-password-value\r\nRESTIC_PASSWORD={WindowsJobScenario.Password}\r\n";
        _files.Private[_declaration.CredentialFile] = credentials;
        Write("restic.env", credentials);
    }

    /// <summary>Writes files below the directory to back up. The content of each is its path.</summary>
    public void Write(params string[] paths)
    {
        foreach (var path in paths)
        {
            Write(path, path);
        }
    }

    /// <summary>Marks a directory as a cache.</summary>
    public void MarkCache(string directory) => Write(directory + "/CACHEDIR.TAG", "Signature: 8a477f597d28d172789f06886806bc55\n");

    /// <summary>Hides the directories and files that the repository holds, so that a backup which asks for one of them is incomplete.</summary>
    public void HideRepositoryData()
    {
        var data = Path.Join(_directory.Path, "repository", "data");
        Directory.Move(data, data + "-hidden");
    }

    /// <summary>Overwrites the directories of the earlier snapshots in the cache.</summary>
    public void DamageCache()
    {
        var cached = Directory.GetFiles(Path.Join(_declaration.Directory, "cache"), "*", SearchOption.AllDirectories)
            .Where(static path => Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path))) == "data").ToArray();
        cached.ShouldNotBeEmpty();
        foreach (var path in cached)
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.WriteAllBytes(path, new byte[new FileInfo(path).Length]);
        }
    }

    /// <summary>Returns the files that the check of the catalog expects in the backup, when no directory is a cache.</summary>
    public string[] Expected()
    {
        BackupJob job = new(
            BackupPlatform.Windows,
            new BackupPath(BackupPlatform.Windows, _declaration.Root),
            [.. _declaration.Excludes!.Select(static exclude => new ExcludePattern(exclude, BackupPlatform.Windows, null))],
            [new BackupPath(BackupPlatform.Windows, _declaration.CredentialFile)]);
        return [.. FilesBelow(_declaration.Root).Where(path => !job.Omits(new BackupPath(BackupPlatform.Windows, Path.Join(_declaration.Root, path)).Written))];
    }

    /// <summary>Runs the job as the scheduled task does.</summary>
    public async Task<CommandRun> BackUp()
    {
        var settings = JsonSerializer.SerializeToUtf8Bytes(WindowsJobSettings.Create(_declaration, _restic), BackupsJsonContext.Default.WindowsJobDocument);
        var path = Path.Join(_declaration.Directory, "job.json");
        _files.Installed[path] = settings;
        WorkerHost host = new(
            Path.Join(_declaration.Directory, "backup-worker.exe"),
            Environment.SystemDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            IsElevated: true);
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        var exitCode = await WindowsBackupWorker.Run(
            ["run", "--settings", path, "--sha256", Convert.ToHexString(SHA256.HashData(settings))],
            () => new WindowsJob(_files, new LocalRepositoryRunner(this), Stream, host, TimeProvider.System),
            output,
            error,
            TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Restores the newest snapshot into an empty directory and returns its files, relative to the directory of the backup.</summary>
    public async Task<string[]> Restore()
    {
        // WHY: The whole snapshot also holds the directories above, whose access rules would keep the target from being deleted. restic names C:\name /C/name.
        var snapshot = "latest:/" + _declaration.Root.Replace(":", string.Empty, StringComparison.Ordinal).Replace('\\', '/');
        var target = Directory.CreateDirectory(Path.Join(_directory.Path, "restored")).FullName;
        ProcessStartInfo startInfo = new(_restic.Path, ["--no-cache", "restore", snapshot, "--verify", "--target", target]) { UseShellExecute = false };
        startInfo.Environment["RESTIC_PASSWORD"] = WindowsJobScenario.Password;
        var run = await Run(startInfo, TestContext.Current.CancellationToken);
        run.ExitCode.ShouldBe(0, run.StandardError);

        var files = FilesBelow(target);
        foreach (var file in files)
        {
            var restored = await File.ReadAllBytesAsync(Path.Join(target, file), TestContext.Current.CancellationToken);
            var original = await File.ReadAllBytesAsync(Path.Join(_declaration.Root, file), TestContext.Current.CancellationToken);
            restored.ShouldBe(original, file);
        }

        return files;
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    private static string[] FilesBelow(string root) =>
        [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    private void Write(string path, string content)
    {
        var file = Path.Join(_declaration.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private async Task<int> Stream(ProcessStartInfo startInfo, Stream output, Stream error, CancellationToken cancellationToken)
    {
        startInfo.ArgumentList.Remove("--use-fs-snapshot").ShouldBeTrue();
        var run = await Run(startInfo, cancellationToken);
        await output.WriteAsync(Encoding.UTF8.GetBytes(run.StandardOutput), cancellationToken);
        await error.WriteAsync(Encoding.UTF8.GetBytes(run.StandardError), cancellationToken);
        return run.ExitCode;
    }

    private async Task<ProcessOutput> Run(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        startInfo.Environment["RESTIC_REPOSITORY"] = Path.Join(_directory.Path, "repository");
        return await _runner.Run(startInfo, null, cancellationToken);
    }

    /// <summary>Runs the short commands of the job against the local repository.</summary>
    private sealed class LocalRepositoryRunner(ResticRestoreScenario scenario) : IProcessRunner
    {
        /// <inheritdoc />
        public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
            await scenario.Run(startInfo, cancellationToken);
    }
}
