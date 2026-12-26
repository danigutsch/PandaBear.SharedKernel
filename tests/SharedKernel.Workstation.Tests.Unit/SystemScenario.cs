using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A WSL distribution whose system files change as the programs of root are told, and whose journald reads its real files.</summary>
[SupportedOSPlatform("linux")]
internal sealed class SystemScenario : IDisposable
{
    /// <summary>The permissions of an installed file.</summary>
    public const UnixFileMode Readable = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    private readonly TemporaryDirectory _system = new();

    /// <summary>Creates a distribution without settings.</summary>
    public SystemScenario()
    {
        Observer = ScriptedProcessRunner.Answering(Observe);
        Privileged = ScriptedProcessRunner.Answering(Change);
        File.SetUnixFileMode(Home.Assets, HomeFileModes.OwnerOnlyDirectory);
        RuntimeDirectory = Directory.CreateDirectory(PathOf("run/user/1000"), HomeFileModes.OwnerOnlyDirectory).FullName;
        Write("proc/sys/kernel/osrelease", "6.6.0-microsoft-standard-WSL2\n");
        Write("proc/meminfo", "MemTotal:       16000000 kB\nMemFree:         1000 kB\n");
    }

    /// <summary>Gets the repository.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets what runs the programs that only read.</summary>
    public ScriptedProcessRunner Observer { get; }

    /// <summary>Gets what runs the programs of root.</summary>
    public ScriptedProcessRunner Privileged { get; }

    /// <summary>Gets or sets the private runtime directory of the account.</summary>
    public string? RuntimeDirectory { get; set; }

    /// <summary>Gets the directory that holds the files of the system.</summary>
    public string Root => _system.Path;

    /// <summary>Gets or sets what <c>nproc</c> prints.</summary>
    public string Processors { get; set; } = "8\n";

    /// <summary>Gets or sets the owner and the group that <c>stat</c> prints for every installed file.</summary>
    public ProcessOutput Ownership { get; set; } = new(0, "0:0\n");

    /// <summary>Gets or sets what decides that a command of root fails.</summary>
    public Func<string, bool> Fails { get; set; } = static _ => false;

    /// <summary>Gets or sets what answers a program that only reads, before the answers of a WSL distribution.</summary>
    public Func<RecordedProcessRun, ProcessOutput?> Reads { get; set; } = static _ => null;

    /// <summary>Gets or sets what a successful command of root changes besides the files.</summary>
    public Action<string> Changed { get; set; } = static _ => { };

    /// <summary>Gets the commands of root, with the paths of the sources left out.</summary>
    public string[] Commands => [.. Privileged.Runs.Select(Command)];

    /// <summary>Writes a file of the system, as another program does.</summary>
    public SystemScenario Write(string path, string content)
    {
        CreateParent(path);
        File.WriteAllText(PathOf(path), content);
        File.SetUnixFileMode(PathOf(path), Readable);
        return this;
    }

    /// <summary>Writes a source that only the account can change.</summary>
    public SystemScenario WithSource(string name, string content)
    {
        Home.WithSource(name, content);
        File.SetUnixFileMode(Path.Join(Home.Assets, name), HomeFileModes.OwnerOnly);
        return this;
    }

    /// <summary>Returns the content of a file of the system, or <see langword="null"/>.</summary>
    public string? Read(string path) => File.Exists(PathOf(path)) ? File.ReadAllText(PathOf(path)) : null;

    /// <summary>Returns the full path of a file of the system.</summary>
    public string PathOf(string path) => Path.Join(_system.Path, path);

    /// <summary>Creates the step for <c>wsl.conf</c>.</summary>
    public WslConfStep Conf(params (string Section, string Key, string Value)[] keys) => new(
        new WslDeclaration(keys.GroupBy(static key => key.Section).ToDictionary(
            static section => section.Key,
            static section => (IReadOnlyDictionary<string, string>)section.ToDictionary(static key => key.Key, static key => key.Value))),
        RuntimeDirectory,
        Observer,
        Privileged)
    {
        SystemRoot = Root,
    };

    /// <summary>Creates the step for the limits <c>SystemMaxUse=1G</c> and <c>MaxRetentionSec=30d</c>.</summary>
    public WslJournalStep Journal() =>
        new(new WslDeclaration(journal: new Dictionary<string, string> { ["SystemMaxUse"] = "1G", ["MaxRetentionSec"] = "30d" }), RuntimeDirectory, Observer, Privileged)
        {
            SystemRoot = Root,
        };

    /// <summary>Creates the step for system files.</summary>
    public SystemFilesStep Files(bool updateDconf, params (string Source, string Target)[] files) =>
        new(
            new SystemFilesDeclaration(
                [.. files.Select(static file => new SystemFileEntry(file.Source, file.Target))], updateDconf, otherTargets: [.. files.Select(static file => file.Target)]),
            Home.Assets,
            RuntimeDirectory,
            Observer,
            Privileged)
        {
            SystemRoot = Root,
        };

    /// <inheritdoc />
    public void Dispose()
    {
        _system.Dispose();
        Home.Dispose();
    }

    private static string Command(RecordedProcessRun run) => run.Arguments is ["-D", "-m", var mode, "--", _, var target]
        ? $"install {mode} {target}"
        : $"{Path.GetFileName(run.FileName)} {string.Join(' ', run.Arguments)}";

    /// <summary>Creates the directories of a file without write access for others, whatever the umask of the developer is.</summary>
    private void CreateParent(string path) => Directory.CreateDirectory(
        Path.GetDirectoryName(PathOf(path))!,
        HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

    private ProcessOutput Observe(RecordedProcessRun run)
    {
        if (Reads(run) is { } answer)
        {
            return answer;
        }

        if (run.FileName == "/usr/bin/nproc")
        {
            return new ProcessOutput(0, Processors);
        }

        if (run.Arguments is ["--format=%u:%g", "--", _])
        {
            run.FileName.ShouldBe("/usr/bin/stat");
            return Ownership;
        }

        run.FileName.ShouldBe("/usr/bin/systemd-analyze");
        run.Arguments.ShouldBe([$"--root={Root}", "--no-pager", "cat-config", "systemd/journald.conf"]);
        CreateParent("etc/systemd/journald.conf.d/any");
        var directory = PathOf("etc/systemd/journald.conf.d");
        var files = Directory.GetFiles(directory).Order(StringComparer.Ordinal).Select(static file => $"# {file}\n{File.ReadAllText(file)}\n");
        return new ProcessOutput(0, "# /etc/systemd/journald.conf\n[Journal]\n#SystemMaxUse=\n" + string.Concat(files));
    }

    private ProcessOutput Change(RecordedProcessRun run)
    {
        if (Fails(Command(run)))
        {
            return new ProcessOutput(1, string.Empty, "Refused.");
        }

        switch ((string[])[.. run.Arguments])
        {
            case ["-D", "-m", var mode, "--", var source, var target]:
                CreateParent(target);
                File.Copy(source, PathOf(target), overwrite: true);
                File.SetUnixFileMode(PathOf(target), (UnixFileMode)Convert.ToInt32(mode, 8));
                break;
            case ["-f", "--", var target] when File.Exists(PathOf(target)):
                File.Delete(PathOf(target));
                break;
        }

        Changed(Command(run));
        return new ProcessOutput(0, string.Empty);
    }
}
