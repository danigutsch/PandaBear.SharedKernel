using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>
/// A throwaway home with a pinned program and restic variables, a repository with the configuration and an encrypted inventory, and a
/// runner in place of restic and of the vault. By default everything is valid and the latest snapshot is one day old.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class BackupScenario : IDisposable
{
    /// <summary>The password of the account in the local credentials.</summary>
    public const string AccountPassword = "account-password-value";
    /// <summary>The password of the repository in the local credentials.</summary>
    public const string RepositoryPassword = "repository-password-value";
    /// <summary>The repository of the local credentials.</summary>
    public const string Endpoint = "https://backup.example.invalid/laptop/files";
    /// <summary>The path of the encrypted inventory.</summary>
    public const string Inventory = "secrets/fleet.sops.json";
    /// <summary>The path of the plain inventory.</summary>
    public const string PlainInventory = "config/fleet.json";
    /// <summary>The root of the backups of the other machines.</summary>
    public const string MachineRoot = @"C:\Users\example";
    /// <summary>The recipient of the inventory.</summary>
    public const string Recipient = "age1s6ljywnmxkxndew9qztcjgfa3lsqfwe0rec66a9jjugzuxaagg3sgumkyf";
    private const string ReaderDirectory = "/readers/";
    private const string Program = "the content of the pinned program";

    /// <summary>The time of the clock.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the scenario.</summary>
    public BackupScenario()
    {
        var root = FilePaths.ResolveLinks(_directory.Path);
        Home = Directory.CreateDirectory(Path.Join(root, "home")).FullName;
        Root = Directory.CreateDirectory(Path.Join(root, "repository")).FullName;
        Temporary = Directory.CreateDirectory(Path.Join(root, "temporary")).FullName;
        Runner = new ScriptedProcessRunner((_, _, token) =>
        {
            RunToken = token;
            return Task.FromResult(Answer(Runner!.Runs[^1]));
        });
        Sops = new FakeSopsTool(_ => DecryptionFails ? Result.Invalid<SecretBytes>("no identity fits", "identity", "no identity fits") : Result.Ok(SecretBytes.CopyOf(Encoding.UTF8.GetBytes(InventoryJson))));
        WriteHome("bin/restic", Program);
        File.SetUnixFileMode(Path.Join(Home, "bin/restic"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        WriteEnvironment($"# comment\n\nRESTIC_REPOSITORY=rest:{Endpoint}\nRESTIC_PASSWORD={RepositoryPassword}\nRESTIC_REST_USERNAME=laptop\nRESTIC_REST_PASSWORD={AccountPassword}\n");
        WriteRepository(".config/sharedkernel-secrets.json", $$"""{"version":1,"creationRules":[{"pathRegex":"^secrets/","recipients":["{{Recipient}}"],"minimumRecipients":1}]}""");
        WriteRepository(Inventory, SopsSamples.Json([Recipient]));
        Snapshots = Snapshot(Now.AddDays(-1), Home);
        MachineSnapshots = Snapshot(Now.AddDays(-1), MachineRoot);
    }

    /// <summary>Gets the home directory.</summary>
    public string Home { get; }

    /// <summary>Gets the repository root.</summary>
    public string Root { get; }

    /// <summary>Gets the directory for temporary files.</summary>
    public string Temporary { get; }

    /// <summary>Gets the runner in place of every program.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the tool that decrypts the inventory.</summary>
    public FakeSopsTool Sops { get; }

    /// <summary>Gets or sets what restic lists for the repository of the current machine.</summary>
    public string Snapshots { get; set; }

    /// <summary>Gets or sets what restic lists for the other repositories.</summary>
    public string MachineSnapshots { get; set; }

    /// <summary>Gets or sets the exit code of the list of snapshots.</summary>
    public int ListExitCode { get; set; }

    /// <summary>Gets or sets the exit code of the restore.</summary>
    public int RestoreExitCode { get; set; }

    /// <summary>Gets or sets the runtime directory of the account.</summary>
    public string? RuntimeDirectory { get; set; }

    /// <summary>Gets or sets whether the vault answers.</summary>
    public bool VaultIsUnlocked { get; set; } = true;

    /// <summary>Gets or sets the declared age in days.</summary>
    public string MaxAge { get; set; } = "3";

    /// <summary>Gets or sets the declared digest of the program.</summary>
    public string Digest { get; set; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Program)));

    /// <summary>Gets or sets the declared certificate authorities.</summary>
    public string? CertificateAuthority { get; set; }

    /// <summary>Gets or sets the entries of the proofs, as JSON.</summary>
    public string Proofs { get; set; } = """{ "path": "notes/kept.txt" }""";

    /// <summary>Gets or sets whether the inventory cannot be decrypted.</summary>
    public bool DecryptionFails { get; set; }

    /// <summary>Gets or sets the decrypted inventory.</summary>
    public string InventoryJson { get; set; } = $$"""
        { "version": 1, "server": "https://backup.example.invalid/", "machines": {
          "laptop": { "repository": "laptop/other", "accountPasswordItem": "laptop account", "repositoryPasswordItem": "laptop repository" },
          "desktop": { "repository": "desktop/files", "accountPasswordItem": "desktop account", "repositoryPasswordItem": "desktop repository" },
          "spare": { "dormantReason": "stored in a cupboard" } } }
        """;

    /// <summary>Gets or sets where the inventory comes from, as members of the <c>fleet</c> section.</summary>
    public string FleetMembers { get; set; } = $$""" "inventory": "{{Inventory}}", "ageIdentityFile": "~/identity.txt", "server": "https://backup.example.invalid/" """;

    /// <summary>Gets or sets what the checks report, and where they look for credentials.</summary>
    public BackupCheckOptions? Options { get; set; }

    /// <summary>Gets the files that the restore writes, by their path relative to the root of the backup.</summary>
    public Dictionary<string, string> Restored { get; } = new(StringComparer.Ordinal) { ["notes/kept.txt"] = "kept" };

    /// <summary>Gets or sets what else the restore does with its destination.</summary>
    public Action<string>? OnRestore { get; set; }

    /// <summary>Gets or sets where the restored files go, and whether they are kept.</summary>
    public RestoreOutput Output { get; set; } = new();

    /// <summary>Gets the directories that were reported as kept.</summary>
    public List<string> Kept { get; } = [];

    /// <summary>Gets the paths of the programs that read restored files.</summary>
    public ExecutableMap ReaderPrograms { get; } = new([new("dotnet", ReaderDirectory + "dotnet"), new("zoxide", ReaderDirectory + "zoxide"), new("flatpak", ReaderDirectory + "flatpak")]);

    /// <summary>Gets or sets what a program that reads restored files answers.</summary>
    public Func<RecordedProcessRun, ProcessOutput> OnRead { get; set; } = static _ => new ProcessOutput(0, string.Empty);

    /// <summary>Gets the token of the latest run.</summary>
    public CancellationToken RunToken { get; private set; }

    /// <summary>Gets or sets the clock.</summary>
    public TimeProvider Time { get; set; } = new FixedTimeProvider(Now);

    /// <summary>Gets or sets the declared root of the source.</summary>
    public string SourceRoot { get; set; } = "~";

    /// <summary>Gets or sets the other sources, as JSON that starts with a comma.</summary>
    public string MoreSources { get; set; } = string.Empty;

    /// <summary>Gets or sets the declared root of the machine of the fleet, as JSON text.</summary>
    public string DeclaredMachineRoot { get; set; } = @"C:\\Users\\example";

    /// <summary>Gets the runs of the programs that read restored files.</summary>
    public IReadOnlyList<RecordedProcessRun> ReaderRuns => [.. Runner.Runs.Where(IsReader)];

    /// <summary>Gets the destinations of the restores.</summary>
    public List<string> Destinations { get; } = [];

    /// <summary>Gets the mode and the content of the program at each run of restic.</summary>
    public List<(UnixFileMode Mode, string Content)> Programs { get; } = [];

    /// <summary>Gets the certificate authorities that restic could read at each run.</summary>
    public List<string?> Certificates { get; } = [];

    /// <summary>Gets the runs of restic.</summary>
    public IReadOnlyList<RecordedProcessRun> ResticRuns => [.. Runner.Runs.Where(static run => !IsVault(run) && !IsReader(run))];

    /// <summary>Gets the runs of the vault program.</summary>
    public IReadOnlyList<RecordedProcessRun> VaultRuns => [.. Runner.Runs.Where(IsVault)];

    /// <summary>Returns a list with one snapshot.</summary>
    public static string Snapshot(DateTimeOffset time, string path, char digit = 'a', string tags = "null") => $"[{Row(time, path, digit, tags)}]";

    /// <summary>Returns one snapshot of a list.</summary>
    public static string Row(DateTimeOffset time, string path, char digit = 'a', string tags = "null") =>
        $$"""{"time":"{{time:O}}","paths":["{{path.Replace(@"\", @"\\", StringComparison.Ordinal)}}"],"id":"{{new string(digit, 64)}}","tags":{{tags}},"hostname":"host"}""";

    /// <summary>Writes a file below the home directory.</summary>
    public void WriteHome(string path, string content) => Write(Home, path, content);

    /// <summary>Writes a file below the repository root.</summary>
    public void WriteRepository(string path, string content) => Write(Root, path, content);

    /// <summary>Declares the plain inventory, its server, and writes the content.</summary>
    public void UsePlainInventory(string content, string server = "https://backup.example.invalid/")
    {
        FleetMembers = $$""" "inventory": "{{PlainInventory}}", "server": "{{server}}" """;
        WriteRepository(PlainInventory, content);
    }

    /// <summary>Puts something else in place of the plain inventory: <c>missing</c>, <c>link</c>, <c>linked directory</c>, <c>directory</c>, or <c>too large</c>.</summary>
    public void ReplacePlainInventory(string kind)
    {
        var path = Path.Join(Root, PlainInventory);
        var directory = Path.GetDirectoryName(path)!;
        switch (kind)
        {
            case "link":
                File.Move(path, path + ".target");
                File.CreateSymbolicLink(path, path + ".target");
                break;
            case "linked directory":
                Directory.Move(directory, directory + ".target");
                Directory.CreateSymbolicLink(directory, directory + ".target");
                break;
            case "too large":
                File.AppendAllText(path, new string(' ', 1024 * 1024));
                break;
            case "directory":
                File.Delete(path);
                Directory.CreateDirectory(path);
                break;
            case "missing":
                File.Delete(path);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "The scenario has no such replacement.");
        }
    }

    /// <summary>Restores into a target.</summary>
    public void RestoreTo(string target) => Output = new RestoreOutput { Target = target, OnKept = Record };

    /// <summary>Restores into the directory for temporary files and chooses whether the files stay.</summary>
    public void KeepFiles(bool keeps) => Output = new RestoreOutput { KeepsTemporaryFiles = keeps, OnKept = Record };

    /// <summary>Restores a file and declares that an application reads it.</summary>
    public void DeclareReader(string path, string reader)
    {
        Restored[path] = "the settings";
        Proofs = $$"""{ "path": "{{path}}", "reader": "{{reader}}" }""";
    }

    /// <summary>Restores a file with the content and returns the finding of its proof.</summary>
    /// <param name="content">The content.</param>
    /// <param name="expectation">The members of the proof next to its path, as JSON.</param>
    public async Task<BackupFinding> ProveContent(string content, string expectation)
    {
        Restored["notes/kept.txt"] = content;
        Proofs = $$"""{ "path": "notes/kept.txt", {{expectation}} }""";
        var findings = await ProveSource();
        return findings[1];
    }

    /// <summary>Restores a certificate and its private key, and declares the proof of both.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="key">The content of the private key.</param>
    /// <param name="mode">The mode of the private key.</param>
    public void RestoreDevice(TestCertificate certificate, string key, UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite)
    {
        Restored["sync/cert.pem"] = certificate.Pem;
        Restored["sync/key.pem"] = key;
        OnRestore = destination => File.SetUnixFileMode(Path.Join(destination, "sync/key.pem"), mode);
        Proofs = $$"""{ "path": "sync/cert.pem", "syncthingDevice": "{{certificate.Device}}", "syncthingKey": "sync/key.pem" }""";
    }

    /// <summary>Writes the credential file.</summary>
    public void WriteEnvironment(string content, UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite)
    {
        WriteHome("restic.env", content);
        File.SetUnixFileMode(Path.Join(Home, "restic.env"), mode);
    }

    /// <summary>Makes <c>laptop</c> the only machine of the inventory.</summary>
    /// <param name="repository">The path of its repository on the server.</param>
    public void ListOnlyLaptop(string repository) => InventoryJson = $$"""
        { "version": 1, "server": "https://backup.example.invalid/", "machines": {
          "laptop": { "repository": "{{repository}}", "accountPasswordItem": "laptop account", "repositoryPasswordItem": "laptop repository" } } }
        """;

    /// <summary>Declares another source after the first one, with a credential file of its own.</summary>
    /// <param name="name">The name, which is also that of the credential file.</param>
    /// <param name="repository">The path of the repository on the server, which starts with the account.</param>
    /// <param name="password">The password of the repository.</param>
    public void AddSource(string name, string repository, string password)
    {
        WriteHome(name + ".env", $"RESTIC_REPOSITORY=rest:https://backup.example.invalid/{repository}\nRESTIC_PASSWORD={password}\nRESTIC_REST_USERNAME={repository.Split('/')[0]}\nRESTIC_REST_PASSWORD={AccountPassword}\n");
        File.SetUnixFileMode(Path.Join(Home, name + ".env"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        MoreSources += $$""", { "name": "{{name}}", "environmentFile": "~/{{name}}.env", "root": "~" }""";
    }

    /// <summary>Writes the configuration and returns the verifier that reads it.</summary>
    public async Task<BackupVerifier> Verifier()
    {
        var authority = CertificateAuthority is null ? string.Empty : $", \"certificateAuthority\": \"{CertificateAuthority}\"";
        WriteRepository(BackupsConfiguration.RelativePath, $$"""
            { "version": 1, "maxAgeDays": {{MaxAge}},
              "restic": { "path": "~/bin/restic", "sha256": "{{Digest}}"{{authority}} },
              "sources": [{ "name": "home", "environmentFile": "~/restic.env", "root": "{{SourceRoot}}", "proofs": [{{Proofs}}] }{{MoreSources}}],
              "fleet": { {{FleetMembers}},
                "vault": { "program": "/usr/bin/vault", "accountPasswordField": "login", "repositoryPasswordField": "key" },
                "proofs": [{ "machine": "desktop", "root": "{{DeclaredMachineRoot}}", "proofs": [{{(Proofs.Length == 0 ? """{ "path": "notes/kept.txt" }""" : Proofs)}}] },
                           { "machine": "spare", "root": "/home/example", "proofs": [{ "path": "notes/kept.txt" }] }] } }
            """);
        var configuration = await BackupsConfiguration.Read(Root, TestContext.Current.CancellationToken);
        return new BackupVerifier(Root, configuration, new BackupHost { Home = Home, TemporaryDirectory = Temporary, Runner = Runner, Sops = () => Sops, RuntimeDirectory = RuntimeDirectory, ReaderPrograms = ReaderPrograms, Time = Time }, Options);
    }

    /// <summary>Checks the one declared source.</summary>
    public async Task<BackupFinding> CheckSource()
    {
        var verifier = await Verifier();
        var findings = await verifier.CheckSources(TestContext.Current.CancellationToken);
        return findings.ShouldHaveSingleItem();
    }

    /// <summary>Checks the fleet.</summary>
    public async Task<IReadOnlyList<BackupFinding>> CheckFleet()
    {
        var verifier = await Verifier();
        return await verifier.CheckFleet(TestContext.Current.CancellationToken);
    }

    /// <summary>Proves the one declared source.</summary>
    public async Task<IReadOnlyList<BackupFinding>> ProveSource(string? snapshotId = null)
    {
        var verifier = await Verifier();
        return await verifier.ProveSource("home", snapshotId, Output, TestContext.Current.CancellationToken);
    }

    /// <summary>Proves a machine of the fleet.</summary>
    public async Task<IReadOnlyList<BackupFinding>> ProveMachine(string name = "desktop")
    {
        var verifier = await Verifier();
        return await verifier.ProveMachine(name, null, Output, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    private static bool IsVault(RecordedProcessRun run) => run.FileName == "/usr/bin/vault";

    private static bool IsReader(RecordedProcessRun run) => run.FileName.StartsWith(ReaderDirectory, StringComparison.Ordinal);

    private static void Write(string root, string path, string content)
    {
        var file = Path.Join(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private Task Record(string path)
    {
        Kept.Add(path);
        return Task.CompletedTask;
    }

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (IsVault(run))
        {
            return run.Arguments[0] == "unlocked"
                ? new ProcessOutput(VaultIsUnlocked ? 0 : 1, string.Empty)
                : new ProcessOutput(0, $"{run.Arguments[2]} of {run.Arguments[^1]}\n");
        }

        if (IsReader(run))
        {
            return OnRead(run);
        }

        Programs.Add((File.GetUnixFileMode(run.FileName), File.ReadAllText(run.FileName)));
        Certificates.Add(run.StartInfo.Environment.TryGetValue("RESTIC_CACERT", out var file) ? File.ReadAllText(file!) : null);
        if (run.Arguments.Contains("snapshots"))
        {
            var isOwn = run.StartInfo.Environment["RESTIC_REPOSITORY"] == "rest:" + Endpoint;
            return new ProcessOutput(ListExitCode, isOwn ? Snapshots : MachineSnapshots, ListExitCode == 0 ? string.Empty : "Fatal: " + RepositoryPassword);
        }

        var destination = run.Arguments.SkipWhile(static argument => argument != "--target").ElementAt(1);
        Destinations.Add(destination);
        foreach (var (path, content) in Restored)
        {
            Write(destination, path, content);
        }

        OnRestore?.Invoke(destination);
        return new ProcessOutput(RestoreExitCode, string.Empty);
    }
}
