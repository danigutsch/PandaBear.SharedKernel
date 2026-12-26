using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>An installed job with its approved restic and private credentials, and a runner in place of restic.</summary>
internal sealed class WindowsJobScenario
{
    /// <summary>The password of the repository.</summary>
    public const string Password = "repository-password-value";
    private const string SettingsPath = @"C:\Tools\Backup\job.json";

    /// <summary>The path of the worker.</summary>
    public const string WorkerPath = @"C:\Tools\Backup\backup-worker.exe";

    /// <summary>Creates a job whose restic ends with these exit codes in turn.</summary>
    public WindowsJobScenario(params int[] exitCodes)
    {
        Runner = ScriptedProcessRunner.InOrder([.. exitCodes.Select(static code => new ProcessOutput(code, Password, string.Empty))]);
        var restic = Encoding.UTF8.GetBytes("restic program");
        Restic = ApprovedFile.In(@"C:\Tools\Backup", "restic", Convert.ToHexString(SHA256.HashData(restic)), ".exe");
        Files.Installed[Restic.Path] = restic;
        var declaration = WindowsTaskScenario.Declare();
        CredentialFile = declaration.CredentialFile;
        Files.Private[CredentialFile] = $"RESTIC_REPOSITORY=rest:{declaration.Repository}\r\nRESTIC_REST_USERNAME=laptop\r\nRESTIC_REST_PASSWORD=account-password-value\r\nRESTIC_PASSWORD={Password}\r\n";
        Install(JsonSerializer.SerializeToUtf8Bytes(WindowsJob.Job(declaration, Restic), BackupsJsonContext.Default.WindowsJobDocument));
    }

    /// <summary>Gets the runner in place of restic.</summary>
    public ScriptedProcessRunner Runner { get; init; }

    /// <summary>Gets the files.</summary>
    public FakeWindowsFiles Files { get; } = new();

    /// <summary>Gets the approved restic.</summary>
    public ApprovedFile Restic { get; }

    /// <summary>Gets the credential file.</summary>
    public string CredentialFile { get; }

    /// <summary>Gets or sets whether the worker has administrator rights.</summary>
    public bool IsElevated { get; set; } = true;

    /// <summary>Gets the digest of the settings in the arguments of the task.</summary>
    public string SettingsDigest { get; private set; } = string.Empty;

    /// <summary>Installs settings and approves them.</summary>
    public void Install(byte[] settings)
    {
        Files.Installed[SettingsPath] = settings;
        SettingsDigest = Convert.ToHexString(SHA256.HashData(settings));
    }

    /// <summary>Replaces a text of the credential file.</summary>
    public void EditCredentials(string before, string after) =>
        Files.Private[CredentialFile] = Files.Private[CredentialFile].Replace(before, after, StringComparison.Ordinal);

    /// <summary>Runs the worker with the arguments of the task.</summary>
    public async Task<CommandRun> Run() => await Run("run", "--settings", SettingsPath, "--sha256", SettingsDigest);

    /// <summary>Runs the worker.</summary>
    public async Task<CommandRun> Run(params string[] arguments)
    {
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        var exitCode = await WindowsBackupWorker.Run(
            arguments, () => new WindowsJob(Files, Runner, new WorkerHost(WorkerPath, @"C:\Windows\System32", @"C:\ProgramData", IsElevated)), output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }
}
