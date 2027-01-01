using System.CommandLine;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Backups.Restic;
using SharedKernel.Backups.Restic.Tests.Unit;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Runs the real command tree over a repository root that is the home directory too, with a script in place of restic.</summary>
internal sealed class BackupsHarness : IDisposable
{
    private const string Program = "restic";

    /// <summary>The time of the fixed clock.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _root = new();
    private readonly TemporaryDirectory _temporary = new();

    /// <summary>Creates a home with one source, whose latest snapshot is <paramref name="ageDays"/> days old.</summary>
    public BackupsHarness(int ageDays = 0)
    {
        var time = Now.AddDays(-ageDays).ToString("O", CultureInfo.InvariantCulture);
        Runner = ScriptedProcessRunner.Answering(run =>
        {
            if (run.Arguments.Contains("restore"))
            {
                File.WriteAllText(Path.Join(run.Arguments.SkipWhile(static argument => argument != "--target").ElementAt(1), "kept.txt"), "kept");
            }

            return new ProcessOutput(0, $$"""[{"time":"{{time}}","paths":["{{Root}}", "{{OtherPath}}"],"id":"{{new string('a', 64)}}"}]""");
        });
        Write(Program, Program, "700");
        Write("restic.env", "RESTIC_REPOSITORY=rest:https://backup.example.invalid/a/b\nRESTIC_PASSWORD=secret-text\n", "600");
        WriteConfiguration($$"""
            { "version": 1, "restic": { "path": "~/restic", "sha256": "{{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Program)))}}" },
              "sources": [{ "name": "home", "environmentFile": "~/restic.env", "root": "~", "home": "/home/example", "proofs": [{ "path": "kept.txt" }] }] }
            """);
    }

    /// <summary>Gets or sets the text of standard input, or <see langword="null"/> for a terminal.</summary>
    public string? Input { get; set; }

    /// <summary>Gets the notifications that were sent.</summary>
    public List<string> Sent { get; } = [];

    /// <summary>Gets or sets what the address of the notifications answers.</summary>
    public HttpStatusCode NotificationAnswer { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets the home directory of the account that runs the tool, or <see langword="null"/> for <see cref="Root"/>.</summary>
    public string? CallerHome { get; set; }

    /// <summary>Gets or sets another path of the snapshot than <see cref="Root"/>, as the text of a JSON string.</summary>
    public string OtherPath { get; set; } = "/srv";

    /// <summary>Gets the runner in place of restic and the vault program.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets what the task commands asked for.</summary>
    public List<(WindowsTaskDeclaration Declaration, WindowsTaskFiles Files, bool IsApply)> TaskRequests { get; } = [];

    /// <summary>Gets what the credentials commands asked for: the declaration, and whether to write.</summary>
    public List<(WindowsTaskDeclaration Declaration, bool IsApply)> CredentialRequests { get; } = [];

    /// <summary>Gets or sets what the task and credentials commands find.</summary>
    public BackupVerdict TaskVerdict { get; set; }

    /// <summary>Gets or sets what the task and credentials commands fail with.</summary>
    public Exception? TaskFailure { get; set; }

    /// <summary>Gets the repository root and home directory.</summary>
    public string Root => IO.FilePaths.ResolveLinks(_root.Path);

    /// <summary>Gets the directory for temporary files.</summary>
    public string Temporary => IO.FilePaths.ResolveLinks(_temporary.Path);

    /// <summary>Writes the configuration.</summary>
    public void WriteConfiguration(string json) => Write(BackupsConfiguration.RelativePath, json, "600");

    /// <summary>Writes a configuration with a report section and, unless <paramref name="report"/> is <see langword="null"/>, the report.</summary>
    /// <param name="report">The content of the report.</param>
    public void WriteReportConfiguration(string? report)
    {
        var path = Path.Join(Root, "last-run.json");
        if (report is not null)
        {
            File.WriteAllText(path, report);
        }

        WriteConfiguration($$"""
            { "version": 1, "report": { "path": "{{path.Replace("\\", "/", StringComparison.Ordinal)}}", "notifyAddress": "https://notify.example.invalid/topic" } }
            """);
    }

    /// <summary>
    /// Writes a configuration with a plain inventory of three machines: the credential file is for <c>laptop</c>, only the vault has the passwords of
    /// <c>desktop</c>, and <c>spare</c> is dormant.
    /// </summary>
    /// <param name="inventory">Another inventory of the same server, or <see langword="null"/>.</param>
    public void WriteFleet(string? inventory = null)
    {
        Write("restic.env", "RESTIC_REPOSITORY=rest:https://backup.example.invalid/laptop\nRESTIC_PASSWORD=secret-text\nRESTIC_REST_USERNAME=laptop\nRESTIC_REST_PASSWORD=secret-text\n", "600");
        Write("fleet.json", inventory ?? """
            { "version": 1, "server": "https://backup.example.invalid/", "machines": {
              "desktop": { "repository": "desktop/files", "accountPasswordItem": "item-name", "repositoryPasswordItem": "item-name" },
              "laptop": { "repository": "laptop", "accountPasswordItem": "item-name", "repositoryPasswordItem": "item-name" },
              "spare": { "dormantReason": "stored in a cupboard", "blockedBy": "a missing disk" } } }
            """, "600");
        WriteConfiguration($$"""
            { "version": 1, "restic": { "path": "~/restic", "sha256": "{{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Program)))}}" },
              "sources": [{ "name": "home", "environmentFile": "~/restic.env", "root": "~" }],
              "fleet": { "inventory": "fleet.json", "server": "https://backup.example.invalid", "vault": { "program": "/usr/bin/vault" },
                "proofs": [{ "machine": "desktop", "root": "{{Root}}", "proofs": [{ "path": "kept.txt" }] }, { "machine": "laptop", "root": "{{Root}}", "proofs": [{ "path": "kept.txt" }] }] } }
            """);
    }

    /// <summary>Writes a configuration with one source and its exclude file, for a check that starts no program.</summary>
    /// <param name="root">The root of the source.</param>
    /// <param name="exclude">The one line of the exclude file.</param>
    /// <param name="home">The declared home, or <see langword="null"/>.</param>
    public void WriteExcludingSource(string root, string exclude, string? home)
    {
        Write("excludes.txt", exclude, "600");
        WriteConfiguration($$"""
            { "version": 1, "restic": { "path": "~/restic", "sha256": "{{new string('0', 64)}}" },
              "sources": [{ "name": "home", "environmentFile": "~/restic.env", "root": "{{root}}", "excludeFile": "excludes.txt"{{(home is null ? "" : $", \"home\": \"{home}\"")}} }] }
            """);
    }

    /// <summary>Writes a catalog with one entry of Linux.</summary>
    public void WriteCatalog(string path) => Write(
        BackupCatalog.RelativePath,
        $$"""{ "version": 1, "entries": [{ "name": "My notes", "platform": "linux", "path": "{{path}}", "source": "backup", "recovery": "restore it" }] }""",
        "600");

    /// <summary>Runs a command line.</summary>
    public async Task<CommandRun> Run(params string[] arguments) => await Run(TestContext.Current.CancellationToken, arguments);

    /// <summary>Runs a command line that can be canceled.</summary>
    public async Task<CommandRun> Run(CancellationToken ct, params string[] arguments)
    {
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        InvocationConfiguration configuration = new() { Output = output, Error = error, EnableDefaultExceptionHandler = false };
        using RecordingHandler handler = new(Sent, NotificationAnswer);
        BackupsCommandLine host = new()
        {
            OpenInput = () => Input is null ? null : new MemoryStream(Encoding.UTF8.GetBytes(Input)),
            NotificationHandler = handler,
            Checks = new BackupHost
            {
                Home = CallerHome ?? Root,
                TemporaryDirectory = Temporary,
                Runner = Runner,
                Sops = static () => throw new InvalidOperationException("The host has no sops."),
                Time = new FixedTimeProvider(Now),
            },
            RunTask = (declaration, files, isApply, _) =>
            {
                TaskRequests.Add((declaration, files, isApply));
                return TaskFailure is null
                    ? Task.FromResult<IReadOnlyList<BackupFinding>>([new BackupFinding(declaration.Name, TaskVerdict, "The result.")])
                    : throw TaskFailure;
            },
            RunCredentials = (declaration, isApply, _) =>
            {
                CredentialRequests.Add((declaration, isApply));
                return TaskFailure is null
                    ? Task.FromResult<IReadOnlyList<BackupFinding>>([new BackupFinding(declaration.Name, TaskVerdict, "The result.")])
                    : throw TaskFailure;
            },
        };
        var exitCode = await host.Create(Root).Parse(arguments).InvokeAsync(configuration, ct);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _temporary.Dispose();
        _root.Dispose();
    }

    private void Write(string path, string content, string mode)
    {
        var file = Path.Join(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, (UnixFileMode)Convert.ToInt32(mode, 8));
        }
    }
}
