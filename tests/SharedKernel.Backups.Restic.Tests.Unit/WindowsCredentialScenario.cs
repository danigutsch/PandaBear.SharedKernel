using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A declared credential file on a drive in memory, and an unlocked vault in a distribution. No file exists at the start.</summary>
internal sealed class WindowsCredentialScenario
{
    /// <summary>The credential file.</summary>
    public const string CredentialFile = Directory + @"\restic.env";

    /// <summary>The temporary file of a run.</summary>
    public const string Pending = Directory + @"\.restic.env.backups-pending";

    /// <summary>The lock file.</summary>
    public const string Lock = Directory + @"\.restic.env.backups-lock";

    /// <summary>The directory of the credential file.</summary>
    public const string Directory = @"C:\Users\example";

    /// <summary>The password of the account in the vault.</summary>
    public const string AccountPassword = "account-password=value";

    /// <summary>The password of the repository in the vault.</summary>
    public const string RepositoryPassword = "repository-password-value";

    /// <summary>The content with the credentials of the vault.</summary>
    public const string Content =
        $"RESTIC_REPOSITORY=rest:https://backup.example.invalid/laptop/files\nRESTIC_PASSWORD={RepositoryPassword}\nRESTIC_REST_USERNAME=laptop\nRESTIC_REST_PASSWORD={AccountPassword}\n";

    /// <summary>The output of the programs on standard error, which no message may repeat.</summary>
    public const string Diagnostic = "diagnostic of the vault";

    /// <summary>The access rules of a file that every account can read.</summary>
    public static readonly AccessList Shared = FakeWindowsFileSystem.Private with
    {
        Rules = [.. FakeWindowsFileSystem.Private.Rules!, new AccessRule("S-1-5-32-545", 0x00120089, true)],
    };

    /// <summary>Creates the scenario.</summary>
    public WindowsCredentialScenario()
    {
        System.Directories[@"C:\Users"] = FakeWindowsFileSystem.Protected;
        System.Directories[Directory] = FakeWindowsFileSystem.Private;
        Files = new FakePrivateFiles(System);
        Runner = ScriptedProcessRunner.Answering(run => Answer([.. run.Arguments.Skip(run.Arguments[3] == "/usr/bin/env" ? 5 : 3)]));
    }

    /// <summary>Gets or sets the vault of the declaration.</summary>
    public WindowsVaultDeclaration? Vault { get; set; } = Declare();

    /// <summary>Gets or sets the declared credential file.</summary>
    public string Path { get; set; } = CredentialFile;

    /// <summary>Gets the drive.</summary>
    public FakeWindowsFileSystem System { get; } = new();

    /// <summary>Gets what writes to the drive.</summary>
    public FakePrivateFiles Files { get; }

    /// <summary>Gets or sets the runner in place of <c>wsl.exe</c>.</summary>
    public ScriptedProcessRunner Runner { get; set; }

    /// <summary>Gets the answers of the programs in the distribution. A command that is missing fails.</summary>
    public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal)
    {
        ["/usr/bin/id -u"] = "1000",
        ["/usr/bin/printenv HOME"] = "/home/person",
        ["/home/person/bin/vault unlocked"] = string.Empty,
        ["/home/person/bin/vault get --field password -- laptop account"] = AccountPassword,
        ["/home/person/bin/vault get --field key -- laptop repository"] = RepositoryPassword,
    };

    /// <summary>Returns a valid declaration of the vault.</summary>
    public static WindowsVaultDeclaration Declare() => new("Example Linux", "~/bin/vault", "laptop account", "laptop repository", RepositoryPasswordField: "key");

    /// <summary>Puts a file on the drive that only the account can read, unless other access rules are given.</summary>
    public void Write(string path, string content, AccessList? access = null) =>
        System.Files[path] = (Encoding.UTF8.GetBytes(content), access ?? FakeWindowsFileSystem.Private);

    /// <summary>Returns the text of a file.</summary>
    public string Read(string path) => Encoding.UTF8.GetString(System.Files[path].Content);

    /// <summary>Compares the file, or writes it.</summary>
    public async Task<BackupFinding> Run(bool apply)
    {
        var declaration = WindowsTaskScenario.Declare() with { Vault = Vault, CredentialFile = Path };
        var plan = WindowsBackupCredentials.Plan(declaration, WindowsTaskScenario.Sid, @"C:\Windows\System32", Runner, System, Files);
        var findings = await plan.Run(apply, TestContext.Current.CancellationToken);
        return findings.ShouldHaveSingleItem();
    }

    private ProcessOutput Answer(string[] command) => Answers.TryGetValue(string.Join(' ', command), out var answer)
        ? new ProcessOutput(0, answer + "\n", Diagnostic)
        : new ProcessOutput(1, Diagnostic, Diagnostic);
}
