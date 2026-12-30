namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>
/// A repository whose catalog agrees with one Linux source, which has an exclude file, and with the Windows task. A test changes the part that its
/// case is about.
/// </summary>
internal sealed class CatalogScenario : IDisposable
{
    /// <summary>The declared home directory, which does not have to exist.</summary>
    public const string Home = "/home/example";

    /// <summary>The path of the exclude file.</summary>
    public const string ExcludeFile = "config/excludes.txt";

    private const string Digest = "0000000000000000000000000000000000000000000000000000000000000000";

    private readonly TemporaryDirectory _root = new();

    /// <summary>Creates the scenario.</summary>
    public CatalogScenario()
    {
        Write(ExcludeFile, "# large files\n\n$HOME/.cache\n*.iso\n");
        Write("config/editor.json", "{}");
    }

    /// <summary>Gets the repository root.</summary>
    public string Root => IO.FilePaths.ResolveLinks(_root.Path);

    /// <summary>Gets or sets whether the process has the data to compare texts that are not ASCII.</summary>
    public bool HasUnicodeData { get; set; } = true;

    /// <summary>Gets or sets the root of the source.</summary>
    public string SourceRoot { get; set; } = "~";

    /// <summary>Gets or sets the home member of the source, as JSON.</summary>
    public string HomeMember { get; set; } = $", \"home\": \"{Home}\"";

    /// <summary>Gets or sets the other sources, as JSON that starts with a comma.</summary>
    public string MoreSources { get; set; } = string.Empty;

    /// <summary>Gets or sets the excludes of the Windows task, as JSON.</summary>
    public string WindowsExcludes { get; set; } = """ "AppData/Local/Temp" """;

    /// <summary>Gets or sets the root of the Windows task, as JSON text.</summary>
    public string WindowsRoot { get; set; } = @"C:\\Users\\example";

    /// <summary>Gets or sets the credential file of the Windows task, as JSON text.</summary>
    public string WindowsCredentialFile { get; set; } = @"C:\\Users\\example\\restic.env";

    /// <summary>Gets or sets the other members of the Windows task, as JSON that starts with a comma.</summary>
    public string MoreOfWindows { get; set; } = string.Empty;

    /// <summary>Gets or sets the proofs of the source, as JSON.</summary>
    public string Proofs { get; set; } = """{ "path": "notes/kept.txt" }""";

    /// <summary>Gets or sets the root of the proof of a machine, as JSON text.</summary>
    public string MachineRoot { get; set; } = @"C:\\Users\\example";

    /// <summary>Gets the entries, as JSON.</summary>
    public List<string> Entries { get; } =
    [
        """{ "name": "Notes", "platform": "linux", "path": "~/notes", "source": "backup" }""",
        """{ "name": "Editor", "platform": "linux", "path": "~/.config/editor.json", "source": "declared", "declaration": "config/editor.json" }""",
        """{ "name": "Cache", "platform": "linux", "path": "~/.cache", "source": "excluded", "recovery": "programs fill it again" }""",
        """{ "name": "Notes", "platform": "windows", "path": "C:\\Users\\example\\notes", "source": "backup" }""",
        """{ "name": "Temp", "platform": "windows", "path": "C:\\Users\\Example\\appdata\\local\\temp", "source": "excluded", "recovery": "nothing to recover" }""",
    ];

    /// <summary>Gets the platform and the pattern of the exclusions.</summary>
    public List<(string Platform, string Pattern)> Exclusions { get; } =
        [("linux", "$HOME/.cache"), ("linux", "*.iso"), ("windows", "AppData/Local/Temp")];

    /// <summary>Gets the names that are only reinstalled, as JSON.</summary>
    public List<string> Reinstalls { get; } = ["""{ "name": "Base", "packages": { "winget": ["Example.Base"] } }"""];

    /// <summary>Gets or sets the private inventory, as the members of a JSON object, or <see langword="null"/>.</summary>
    public string? Inventory { get; set; }

    /// <summary>Gets or sets the installed packages that a check needs, as members of the inventory that start with a comma.</summary>
    public string Installed { get; set; } = """, "installed": { "winget": ["Example.Base"] }""";

    /// <summary>Writes a file of the repository.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Join(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Adds an entry of Linux.</summary>
    public void AddLinux(string name, string path, string source, string more = "") =>
        Entries.Add($$"""{ "name": "{{name}}", "platform": "linux", "path": "{{path}}", "source": "{{source}}"{{more}} }""");

    /// <summary>Declares the Windows task and its entries below <c>~</c>, without the proof of a machine, whose root is an absolute path.</summary>
    public void UseWindowsHome()
    {
        WindowsRoot = "~";
        WindowsCredentialFile = "~/restic.env";
        MachineRoot = Home;
        Entries.RemoveAll(static entry => entry.Contains("\"windows\"", StringComparison.Ordinal));
        AddWindows("Notes", "~/notes", "backup");
        AddWindows("Temp", @"~\\appdata\\local\\temp", "excluded", """, "recovery": "nothing to recover" """);
    }

    /// <summary>Adds an entry of Windows, whose path is JSON text.</summary>
    public void AddWindows(string name, string path, string source, string more = "") =>
        Entries.Add($$"""{ "name": "{{name}}", "platform": "windows", "path": "{{path}}", "source": "{{source}}"{{more}} }""");

    /// <summary>Adds a source with its own exclude file.</summary>
    public void AddSource(string name, string root, string home, string excludes)
    {
        Write($"config/{name}.txt", excludes);
        MoreSources += $$""", { "name": "{{name}}", "environmentFile": "~/{{name}}.env", "root": "{{root}}", "excludeFile": "config/{{name}}.txt", "home": "{{home}}" }""";
    }

    /// <summary>Writes both files and runs the check.</summary>
    public async Task<IReadOnlyList<BackupFinding>> Check()
    {
        var token = TestContext.Current.CancellationToken;
        Write(BackupsConfiguration.RelativePath, $$"""
            { "version": 1, "restic": { "path": "~/restic", "sha256": "{{Digest}}" },
              "sources": [{ "name": "home", "environmentFile": "~/restic.env", "root": "{{SourceRoot}}", "excludeFile": "{{ExcludeFile}}", "proofs": [{{Proofs}}]{{HomeMember}} }{{MoreSources}}],
              "fleet": { "inventory": "a.sops.json", "ageIdentityFile": "~/age.txt", "server": "https://backup.example.invalid", "vault": { "program": "/usr/bin/vault" },
                "proofs": [{ "machine": "desktop", "root": "{{MachineRoot}}", "proofs": [{ "path": "notes/kept.txt" }] }] },
              "windowsTask": { "name": "Example backup", "source": "Example.Backup", "directory": "C:\\Tools\\Backup", "workerSha256": "{{Digest}}",
                "resticSha256": "{{Digest}}", "repository": "https://backup.example.invalid/laptop/files", "account": "laptop",
                "credentialFile": "{{WindowsCredentialFile}}", "root": "{{WindowsRoot}}", "excludes": [{{WindowsExcludes}}]{{MoreOfWindows}} } }
            """);
        var configuration = await BackupsConfiguration.Read(Root, token);
        var catalog = await ReadCatalog(Installed);
        return await catalog.Compare(Root, configuration, HasUnicodeData, token);
    }

    /// <summary>Writes the catalog, and reads it with the inventory.</summary>
    /// <param name="installed">More members of the inventory, which start with a comma.</param>
    public async Task<BackupCatalog> ReadCatalog(string installed = "")
    {
        var token = TestContext.Current.CancellationToken;
        var exclusions = Exclusions.Select(static item => $$"""{ "platform": "{{item.Platform}}", "pattern": "{{item.Pattern}}", "reason": "large", "recovery": "download it" }""");
        Write(
            BackupCatalog.RelativePath,
            $$"""{ "version": 1, "entries": [{{string.Join(',', Entries)}}], "reinstallOnly": [{{string.Join(',', Reinstalls)}}], "exclusions": [{{string.Join(',', exclusions)}}] }""");
        var catalog = await BackupCatalog.Read(Root, token);
        if (Inventory is null)
        {
            return catalog;
        }

        using MemoryStream inventory = new(System.Text.Encoding.UTF8.GetBytes($$"""{ "version": 1, {{Inventory}}{{installed}} }"""));
        return await catalog.AddInventory(inventory, token);
    }

    /// <summary>Returns the message of the refusal of an action, or <see langword="null"/> when it is not refused.</summary>
    public static async Task<string?> RefusalOf<T>(Func<Task<T>> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();
}
