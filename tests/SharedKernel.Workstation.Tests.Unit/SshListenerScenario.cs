using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with systemd and an installed OpenSSH server, whose files and units change as the programs are told.</summary>
[SupportedOSPlatform("linux")]
internal sealed class SshListenerScenario : IDisposable
{
    /// <summary>The settings of the server below the root of the system.</summary>
    public const string Settings = "etc/ssh/sshd_config.d/10-hardening.conf";

    /// <summary>The settings of the socket below the root of the system.</summary>
    public const string SocketSettings = "etc/systemd/system/ssh.socket.d/10-port.conf";

    private const string Source = "ssh/hardening.conf";

    private static readonly ProcessOutput Success = new(0, string.Empty);

    private readonly TemporaryDirectory _system = new();
    private readonly HashSet<string> _active = [];
    private readonly HashSet<string> _enabled = [];

    /// <summary>Creates a host whose server is off.</summary>
    public SshListenerScenario()
    {
        Observer = ScriptedProcessRunner.Answering(Show);
        var changes = ScriptedProcessRunner.Answering(Change);
        Privileged = new ScriptedProcessRunner(async (startInfo, forward, cancellationToken) =>
        {
            var command = $"{Path.GetFileName(startInfo.FileName)} {string.Join(' ', startInfo.ArgumentList)}";
            if (Hangs(command))
            {
                return await new SystemProcessRunner().Run(new ProcessStartInfo("/usr/bin/sleep", ["5"]), forward, cancellationToken);
            }

            var output = await changes.Run(startInfo, forward, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                Interrupted.Add(command);
            }

            return output;
        });
        WithSource("Port {port}\nPermitRootLogin no\nAllowUsers {account}\n");
        SetMode(Home.Assets, HomeFileModes.OwnerOnlyDirectory);
        SetMode(Path.Join(Home.Assets, "ssh"), HomeFileModes.OwnerOnlyDirectory);
        RuntimeDirectory = Directory.CreateDirectory(PathOf("run/user/1000"), HomeFileModes.OwnerOnlyDirectory).FullName;
        Directory.CreateDirectory(PathOf("run/systemd/system"));
        Write("usr/sbin/sshd", string.Empty);
    }

    /// <summary>Gets the home directory and the repository.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets what runs the programs that only read.</summary>
    public ScriptedProcessRunner Observer { get; }

    /// <summary>Gets what runs the programs that change the host.</summary>
    public ScriptedProcessRunner Privileged { get; }

    /// <summary>Gets or sets how long one changing command may run.</summary>
    public TimeSpan CommandLimit { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets or sets the private runtime directory of the account.</summary>
    public string? RuntimeDirectory { get; set; }

    /// <summary>Gets or sets the owner and the group that <c>stat</c> prints for every installed file.</summary>
    public string Ownership { get; set; } = "0:0\n";

    /// <summary>Gets or sets whether systemd knows the socket.</summary>
    public bool HasSocket { get; set; } = true;

    /// <summary>Gets or sets whether systemd still uses earlier unit files.</summary>
    public bool NeedsReload { get; set; }

    /// <summary>Gets or sets what decides the result of a program, or returns <see langword="null"/> for a success.</summary>
    public Func<string, ProcessOutput?> Fail { get; set; } = static _ => null;

    /// <summary>Gets or sets which changing commands a real program replaces that runs for seconds.</summary>
    public Func<string, bool> Hangs { get; set; } = static _ => false;

    /// <summary>Gets the changing commands whose own token was canceled while they ran.</summary>
    public List<string> Interrupted { get; } = [];

    /// <summary>Gets the content of the settings file that the server checked before the installation.</summary>
    public string? Checked { get; private set; }

    /// <summary>Gets the changing commands without the copied files.</summary>
    public string[] Commands =>
    [
        .. Privileged.Runs.Select(Command).Where(static command => !command.StartsWith("install -D", StringComparison.Ordinal)),
    ];

    /// <summary>Gets the units that run, in alphabetical order.</summary>
    public string[] Active => [.. _active.Order(StringComparer.Ordinal)];

    /// <summary>Gets the units that start with the system, in alphabetical order.</summary>
    public string[] Enabled => [.. _enabled.Order(StringComparer.Ordinal)];

    /// <summary>Creates a host on which a unit of the server runs and starts with the system.</summary>
    public static SshListenerScenario Running(string unit = "ssh.socket")
    {
        SshListenerScenario scenario = new();
        scenario._active.Add(unit);
        scenario._enabled.Add(unit);
        return scenario;
    }

    /// <summary>Returns the parts of the only planned change, without the digests.</summary>
    public static string[] Parts(StepObservation observation) =>
        [.. observation.Descriptions().ShouldHaveSingleItem().Split("; ").Select(static part => part.Split(" (SHA-256 ")[0])];

    /// <summary>Declares the settings of the server.</summary>
    public SshListenerScenario WithSource(string content)
    {
        Home.WithSource(Source, content);
        SetMode(Path.Join(Home.Assets, Source), HomeFileModes.OwnerOnly);
        return this;
    }

    /// <summary>Installs the keys of the account.</summary>
    public SshListenerScenario WithKeys(string content, string name = "authorized_keys")
    {
        Home.WithInstalled($".ssh/{name}", content);
        SetMode(Home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);
        return this;
    }

    /// <summary>Writes a file of the system, as another program does.</summary>
    public SshListenerScenario Write(string path, string content)
    {
        CreateParent(path);
        File.WriteAllText(PathOf(path), content);
        SetMode(PathOf(path), HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        return this;
    }

    /// <summary>Removes a file or an empty directory of the system.</summary>
    public SshListenerScenario Without(string path)
    {
        if (Directory.Exists(PathOf(path)))
        {
            Directory.Delete(PathOf(path));
        }

        File.Delete(PathOf(path));
        return this;
    }

    /// <summary>Returns the content of a file of the system.</summary>
    public string System(string path) => File.ReadAllText(PathOf(path));

    /// <summary>Returns the full path of a file of the system.</summary>
    public string PathOf(string path) => Path.Join(_system.Path, path);

    /// <summary>Creates the step for a port and the account <c>example</c>.</summary>
    public SshListenerStep Step(int port = 2222) =>
        new(new SshListenerDeclaration(port, "example", Source), Home.Assets, Home.Home, RuntimeDirectory, Observer, Privileged)
        {
            SystemRoot = _system.Path,
            CommandLimit = CommandLimit,
        };

    /// <inheritdoc />
    public void Dispose()
    {
        _system.Dispose();
        Home.Dispose();
    }

    private static string Command(RecordedProcessRun run) => $"{Path.GetFileName(run.FileName)} {string.Join(' ', run.Arguments)}";

    private static void SetMode(string path, UnixFileMode mode) => File.SetUnixFileMode(path, mode);

    /// <summary>Creates the directories of a file without write access for others, whatever the umask of the developer is.</summary>
    private void CreateParent(string path) => Directory.CreateDirectory(
        Path.GetDirectoryName(PathOf(path))!,
        HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

    private ProcessOutput Show(RecordedProcessRun run)
    {
        if (run.FileName == "/usr/bin/stat")
        {
            run.Arguments.ToArray()[..2].ShouldBe(["--format=%u:%g", "--"]);
            return new ProcessOutput(0, Ownership);
        }

        run.FileName.ShouldBe("/usr/bin/systemctl");
        run.Arguments[0].ShouldBe("show");
        var unit = run.Arguments[^1];
        var isLoaded = unit != "ssh.socket" || HasSocket;
        return new ProcessOutput(0, $"""
            LoadState={(isLoaded ? "loaded" : "not-found")}
            ActiveState={(_active.Contains(unit) ? "active" : "inactive")}
            UnitFileState={(_enabled.Contains(unit) ? "enabled" : "disabled")}
            NeedDaemonReload={(NeedsReload ? "yes" : "no")}
            """);
    }

    private ProcessOutput Change(RecordedProcessRun run)
    {
        var command = Command(run);
        var failure = Fail(command);
        switch ((string[])[.. run.Arguments])
        {
            // WHY: systemd enables a unit also when it cannot start it.
            case ["enable", "--now", var unit]:
                _enabled.Add(unit);
                if (failure is null)
                {
                    _active.Add(unit);
                }

                break;
            case var _ when failure is not null:
                break;
            case ["-D", "-m", var mode, "--", var source, var target]:
                CreateParent(target);
                File.Copy(source, PathOf(target), overwrite: true);
                SetMode(PathOf(target), (UnixFileMode)Convert.ToInt32(mode, 8));
                break;
            case ["-t", "-f", var file]:
                Checked = File.ReadAllText(file);
                break;
            case ["-f", "--", var target]:
                File.Delete(PathOf(target));
                break;
            case ["daemon-reload"]:
                NeedsReload = false;
                break;
            case ["disable", "--now", .. var units]:
                _enabled.ExceptWith(units);
                _active.ExceptWith(units);
                break;
            case ["enable", .. var units]:
                _enabled.UnionWith(units);
                break;
            case ["disable", .. var units]:
                _enabled.ExceptWith(units);
                break;
            case ["start", .. var units]:
                _active.UnionWith(units);
                break;
            case ["stop", .. var units]:
                _active.ExceptWith(units);
                break;
        }

        return failure ?? Success;
    }
}
