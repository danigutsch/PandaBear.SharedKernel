namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with systemd and an installed OpenSSH server, whose units change as <c>systemctl</c> is told.</summary>
internal sealed class SshListenerScenario : IDisposable
{
    private const string Hardening = "ssh/hardening.conf";

    private readonly TemporaryDirectory _system = new();
    private bool _isOn;

    /// <summary>Creates a host whose server is off.</summary>
    public SshListenerScenario()
    {
        Observer = ScriptedProcessRunner.Answering(Show);
        Privileged = ScriptedProcessRunner.Answering(Change);
        Home.WithSource(Hardening, "Port {port}\nPermitRootLogin no\nAllowUsers {account}\n");
        Directory.CreateDirectory(Path.Join(_system.Path, "run/systemd/system"));
        Directory.CreateDirectory(Path.Join(_system.Path, "usr/sbin"));
        File.WriteAllText(Path.Join(_system.Path, "usr/sbin/sshd"), string.Empty);
    }

    /// <summary>Gets the home directory and the repository.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets what runs the programs that only read.</summary>
    public ScriptedProcessRunner Observer { get; }

    /// <summary>Gets what runs the programs that change the host.</summary>
    public ScriptedProcessRunner Privileged { get; }

    /// <summary>Gets or sets whether systemd knows the socket.</summary>
    public bool HasSocket { get; set; } = true;

    /// <summary>Gets or sets whether systemd still uses earlier unit files.</summary>
    public bool NeedsReload { get; set; }

    /// <summary>Gets or sets the result of the check of the server settings.</summary>
    public ProcessOutput Check { get; set; } = new(0, string.Empty);

    /// <summary>Gets the changing commands without the installed files.</summary>
    public string[] Commands =>
    [
        .. Privileged.Runs.Select(static run => $"{Path.GetFileName(run.FileName)} {string.Join(' ', run.Arguments)}")
            .Where(static command => !command.StartsWith("install -D", StringComparison.Ordinal)),
    ];

    /// <summary>Creates a host whose server is on.</summary>
    public static SshListenerScenario Running() => new() { _isOn = true };

    /// <summary>Installs the keys of the account.</summary>
    public SshListenerScenario WithKeys(string content)
    {
        Home.WithInstalled(".ssh/authorized_keys", content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);
        }

        return this;
    }

    /// <summary>Removes a file or an empty directory of the system.</summary>
    public SshListenerScenario Without(string path)
    {
        var full = Path.Join(_system.Path, path);
        if (Directory.Exists(full))
        {
            Directory.Delete(full);
        }

        File.Delete(full);
        return this;
    }

    /// <summary>Returns the content of a file of the system.</summary>
    public string System(string path) => File.ReadAllText(Path.Join(_system.Path, path));

    /// <summary>Returns the full path of a file of the system.</summary>
    public string PathOf(string path) => Path.Join(_system.Path, path);

    /// <summary>Creates the step for port 2222 and the account <c>example</c>.</summary>
    public SshListenerStep Step() =>
        new(new SshListenerDeclaration(2222, "example", Hardening), Home.Assets, Home.Home, Observer, Privileged) { SystemRoot = _system.Path };

    /// <inheritdoc />
    public void Dispose()
    {
        _system.Dispose();
        Home.Dispose();
    }

    private ProcessOutput Show(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/bin/systemctl");
        run.Arguments[0].ShouldBe("show");
        var isSocket = run.Arguments[^1] == "ssh.socket";
        var state = (isSocket && !HasSocket, isSocket && _isOn) switch
        {
            (true, _) => "LoadState=not-found\nActiveState=inactive\nUnitFileState=",
            (_, true) => "LoadState=loaded\nActiveState=active\nUnitFileState=enabled",
            _ => "LoadState=loaded\nActiveState=inactive\nUnitFileState=disabled",
        };
        return new ProcessOutput(0, $"{state}\nNeedDaemonReload={(NeedsReload ? "yes" : "no")}\n");
    }

    private ProcessOutput Change(RecordedProcessRun run)
    {
        switch (run.Arguments)
        {
            case ["-D", "-m", "0644", "--", var staged, var path]:
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path))!);
                File.Copy(staged, PathOf(path), overwrite: true);
                break;
            case ["daemon-reload"]:
                NeedsReload = false;
                break;
            case ["enable", "--now", "ssh.socket"]:
                _isOn = true;
                break;
            case ["disable", "--now", ..] or ["stop", ..]:
                _isOn = false;
                break;
            case ["-t"]:
                return Check;
        }

        return new ProcessOutput(0, string.Empty);
    }
}
