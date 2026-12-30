using SharedKernel.Backups.Restic.Tests.Unit;
using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A physical host that differs from every section that it is given, and that changes as its programs are told.</summary>
[SupportedOSPlatform("linux")]
internal sealed class ConvergeScenario : IDisposable
{
    /// <summary>One copied file.</summary>
    public const string HomeFiles = """ "homeFiles": { "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed", "alias": "alias.conf" }] } """;

    /// <summary>One key of <c>wsl.conf</c>.</summary>
    public const string Wsl = """ "wsl": { "conf": { "boot": { "systemd": "true" } } } """;

    /// <summary>One group of the account, which root changes.</summary>
    public const string Account = """ "account": { "groups": ["render"] } """;

    /// <summary>One ufw rule, which only root can read.</summary>
    public const string Ufw = """ "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """;

    /// <summary>An SSH listener.</summary>
    public const string Listener = """ "sshListener": { "port": 2222, "account": "example", "hardening": "hardening.conf" } """;

    /// <summary>One dconf key.</summary>
    public const string Dconf = """ "dconf": { "settings": { "/org/example/size": "5" } } """;

    /// <summary>One systemd user unit.</summary>
    public const string UserUnits = """ "userUnits": { "units": ["example.timer"] } """;

    /// <summary>One Podman connection.</summary>
    public const string EngineClient = $$""" "engine": { "client": {{Connection}} } """;

    /// <summary>The power settings of a Windows host.</summary>
    public const string Power = """ "acPower": { "standbySeconds": 0, "hibernateSeconds": 0, "markerKey": "SOFTWARE\\Example\\Marker" } """;

    /// <summary>One Hyper-V firewall rule.</summary>
    public const string Firewall = """
        "hyperVFirewall": {
          "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444", "remoteAddresses": ["198.51.100.0/24"],
          "rules": [{ "name": "example-web", "displayName": "Example web", "protocol": "TCP", "port": "8443" }],
          "localAddressCommand": ["/example/overlay"]
        }
        """;

    /// <summary>The engine of another account.</summary>
    private const string Local = """
        { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock",
          "owner": "engine", "group": "engine-users", "mode": "660",
          "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" }
        """;

    /// <summary>The order of the loopback addresses of a Windows host.</summary>
    public const string LoopbackOrder = """ "loopbackOrder": { "preferIpv4": true } """;

    /// <summary>The dynamic ports, the Tailscale mode, a font, and the WSL task of a Windows host.</summary>
    public const string Network = """ "dynamicPorts": { "start": 49152, "count": 16384 }, "tailscale": { "unattended": true }, "fonts": { "files": ["fonts/Example.ttf"] }, "wslBoot": { "task": "example-boot" } """;

    /// <summary>One private file with a value of the document.</summary>
    public const string PrivateFiles = """ "privateFiles": { "receipt": "receipt", "files": [{ "target": "new/token", "format": "raw", "member": "token" }] } """;

    /// <summary>The files of the SSH client.</summary>
    public const string SshClient = """ "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" } """;

    /// <summary>The marker of the authorized keys.</summary>
    public const string AuthorizedKeys = """ "authorizedKeys": { "marker": "# Example v1", "recovery": ".example-recovery" } """;

    /// <summary>One credential of Git with a value of the document.</summary>
    public const string GitCredentials = """ "gitCredentials": { "receipt": "credentials-receipt", "credentials": [{ "address": "https://forge.example.invalid", "userName": "someone", "member": "token" }] } """;

    /// <summary>The encrypted file of each section that needs a document.</summary>
    public const string Documents = """
        "documents": {
          "privateFiles": { "file": "hosts/example.sops.json", "member": "applications" },
          "sshClient": { "file": "hosts/example.sops.json", "member": "sshHosts" },
          "authorizedKeys": { "file": "hosts/example-keys.sops.json" },
          "gitCredentials": { "file": "hosts/example.sops.json", "member": "credentials" }
        }
        """;

    /// <summary>A value of the decrypted documents.</summary>
    public const string Secret = "disposable-value-7f3a";

    private const string Connection = """
        {
          "connection": "example", "user": "example", "host": "127.0.0.1",
          "socketPath": "/run/user/1234/podman/podman.sock", "identityFile": "/example/id_example"
        }
        """;

    private readonly TemporaryDirectory _root;
    private readonly HashSet<string> _done = [];

    /// <summary>Creates a host for the sections.</summary>
    public ConvergeScenario(params string[] sections)
    {
        _root = ConfiguredRoot.Create($$"""{ {{string.Join(',', sections.Prepend("\"version\": 1"))}} }""");
        Runner = ScriptedProcessRunner.Answering(Answer);
        Write("tool.conf", "example");
        Write("usr/bin/dconf", string.Empty);
        Write("usr/sbin/ufw", string.Empty);
        Write("etc/default/ufw", "IPV6=no\n");
        Write("etc/ufw/ufw.conf", "ENABLED=yes\n");
    }

    /// <summary>Returns a section that installs a file as root.</summary>
    /// <param name="source">The path of the file below the root.</param>
    public static string InstalledFrom(string source) =>
        $$""" "systemFiles": { "files": [{ "source": "{{source}}", "target": "/etc/dconf/db/example.d/50-example" }] } """;

    /// <summary>Gets every section that has a step.</summary>
    public static string[] EverySection =>
    [
        HomeFiles, Account, Ufw, Listener, Dconf, UserUnits, Power, Firewall, LoopbackOrder, Network,
        """ "wsl": { "conf": { "boot": { "systemd": "true" } }, "journal": { "SystemMaxUse": "1G" } } """,
        """ "systemFiles": { "files": [{ "source": "greeter", "target": "/etc/dconf/db/example.d/50-greeter" }] } """,
        """ "systemdDropIns": { "files": [{ "unit": "example.service", "name": "50-example.conf", "settings": { "Service": { "MemoryMax": "1G" } } }] } """,
        """ "markerFiles": { "paths": ["/etc/containers/nodocker"] } """,
        """ "cpuPackages": { "vendors": { "GenuineIntel": "intel-microcode" } } """,
        LanRouteHost.Section,
        """ "libvirtNetworks": { "connection": "qemu:///system", "stopped": ["example-net"] } """,
        $$""" "engine": { "server": { "forbiddenUnits": ["example-relay.service"] }, "client": {{Connection}}, "pipe": { "distribution": "Example" }, "local": {{Local}} } """,
    ];

    /// <summary>Gets the root of the repository, which is the home directory and the root of the system too.</summary>
    public string Root => _root.Path;

    /// <summary>Gets or sets another path that leads to the root, which a run then gets.</summary>
    public string? Link { get; set; }

    /// <summary>Gets the runner of every program.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets whether <c>sudo</c> is allowed.</summary>
    public bool AllowElevation { get; set; } = true;

    /// <summary>Gets or sets the WSL distribution of the firewall rules.</summary>
    public string? Distribution { get; set; }

    /// <summary>Gets or sets whether the host runs Windows.</summary>
    public bool IsWindows { get; set; }

    /// <summary>Gets or sets whether the host runs macOS, which is neither Linux nor Windows.</summary>
    public bool IsMacOS { get; set; }

    /// <summary>Gets or sets whether the process has administrator rights.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets or sets the login name of the account.</summary>
    public string LoginName { get; set; } = "example";

    /// <summary>Gets or sets the home directory of the account, which is the root without a value.</summary>
    public string? Home { get; set; }

    /// <summary>Gets or sets the name of the device.</summary>
    public string? Device { get; set; } = "example-desk";

    /// <summary>Gets or sets what reads the documents. Nothing does without a value.</summary>
    public Func<DocumentsDeclaration, bool, CancellationToken, Task<ConvergeDocuments>>? ReadDocuments { get; set; }

    /// <summary>Gets the steps that install programs.</summary>
    public List<IConvergenceStep> PackageSteps { get; } = [];

    /// <summary>Gets the delivered private file.</summary>
    public string PrivateFile => Path.Join(Root, "new/token");

    /// <summary>Gets the file in which the credential helper of <see cref="WithCredentialStore"/> keeps credentials.</summary>
    public string KeptCredentials => Path.Join(Root, "kept-credentials");

    /// <summary>Gets the file with the authorized keys.</summary>
    public string KeyFile => Path.Join(Root, ".ssh/authorized_keys");

    /// <summary>Gets the power schemes.</summary>
    public FakePowerStore PowerStore { get; } = new();

    /// <summary>Gets or sets what happens before a program answers, also one that only reads.</summary>
    public Action<string> Running { get; set; } = static _ => { };

    /// <summary>Gets or sets what happens when a program changes the host, before the change.</summary>
    public Action<string> Changing { get; set; } = static _ => { };

    /// <summary>Gets or sets what decides that a change fails.</summary>
    public Func<string, bool> Fails { get; set; } = static _ => false;

    /// <summary>Gets or sets what <c>stat</c> prints for <c>sudo</c>: a program that runs as its owner without a value.</summary>
    public ProcessOutput SudoStatus { get; set; } = new(0, "89ed\n");

    /// <summary>Gets or sets the first row of <c>ufw status</c>.</summary>
    public string FirstRow { get; set; } = string.Empty;

    /// <summary>Gets or sets the answer of <c>sudo -k</c>.</summary>
    public ProcessOutput Forgotten { get; set; } = new(0, string.Empty);

    /// <summary>Gets or sets the programs for the local network. A run that starts one fails the test without a value.</summary>
    public LanRouteHost? Lan { get; set; }

    /// <summary>Gets the changes in order, by the name of the program that made them.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets the programs that ran, with their arguments.</summary>
    public string[] Commands => [.. Runner.Runs.Select(static run => $"{run.FileName} {string.Join(' ', run.Arguments)}")];

    /// <summary>Gets the copied file.</summary>
    public string HomeFile => Path.Join(Root, "new/tool.conf");

    /// <summary>Gets the described host.</summary>
    public WorkstationHost Host => new()
    {
        Observer = Runner,
        Changer = Runner,
        IsLinux = !IsWindows && !IsMacOS,
        IsWindows = IsWindows,
        IsElevated = IsElevated,
        Home = Home ?? Root,
        Account = LoginName,
        RuntimeDirectory = Root,
        OpenPowerStore = _ => PowerStore,
        FindPodman = static () => "/example/podman",
        OpenFonts = static () => new FakeFontStore(),
        OpenTask = static _ => new AccountTask("S-1-5-21-1", "Example\\user", new FakeTaskStore()),
        OpenPipeHost = () => new FakeEnginePipeHost { StateDirectory = Path.Join(Root, "state"), Profile = Home ?? Root },
        AssignedAddresses = static () => [IPAddress.Parse("198.51.100.7")],
        SystemRoot = Root,
    };

    /// <summary>
    /// Gives the account one Git credential helper, which keeps credentials in a file below the root. The empty value before it drops the
    /// helpers of the machine that runs the test.
    /// </summary>
    public ConvergeScenario WithCredentialStore()
    {
        Write(".gitconfig", $"[credential]\n\thelper =\n\thelper = store --file {KeptCredentials}\n");
        return this;
    }

    /// <summary>Makes the host a WSL distribution.</summary>
    public ConvergeScenario OnWsl()
    {
        Write("proc/sys/kernel/osrelease", "6.6.0-microsoft-standard-WSL2\n");
        return this;
    }

    /// <summary>Writes a file below the root that only its owner can change.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Join(Root, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!, HomeFileModes.OwnerOnlyDirectory);
        File.WriteAllText(file, content);
        File.SetUnixFileMode(file, SystemFile.Mode);
    }

    /// <summary>Runs a plan of every section.</summary>
    public async Task<WorkstationConvergeReport> Plan() => await Run(apply: false, TestContext.Current.CancellationToken);

    /// <summary>Runs an apply of every section.</summary>
    public async Task<WorkstationConvergeReport> Apply() => await Run(apply: true, TestContext.Current.CancellationToken);

    /// <summary>Runs every section.</summary>
    public async Task<WorkstationConvergeReport> Run(bool apply, CancellationToken cancellationToken)
    {
        WorkstationConverge converge = new(Link ?? Root, Host)
        {
            AllowElevation = AllowElevation,
            Distribution = Distribution,
            Device = Device,
            ReadDocuments = ReadDocuments,
            PackageSteps = PackageSteps,
        };
        return await converge.Run(apply, cancellationToken);
    }

    /// <summary>Returns what creates the steps of an apply.</summary>
    public async Task<WorkstationSteps> Steps() => new(
        await WorkstationConfiguration.ReadTrusted(Root, TestContext.Current.CancellationToken),
        Root,
        Host,
        apply: true,
        AllowElevation ? new SudoProcessRunner(Runner, new Dictionary<string, string>()) : null);

    /// <summary>Returns each section and how it ended, in order.</summary>
    public static string[] Outcomes(WorkstationConvergeReport report) =>
        [.. report.Run.Steps.Select(static step => $"{step.Name}: {(step.Executions is [.., var last] ? last.Outcome : step.Observed.Kind)}")];

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.FileName != "/usr/bin/sudo")
        {
            return Program([run.FileName, .. run.Arguments], isElevated: false);
        }

        return run.Arguments is ["-k"]
            ? Forgotten
            : Program([.. run.Arguments.SkipWhile(static argument => argument != "-i").Skip(1).SkipWhile(static argument => !argument.StartsWith('/', StringComparison.Ordinal))], isElevated: true);
    }

    private ProcessOutput Program(string[] command, bool isElevated)
    {
        Running(string.Join(' ', command));
        return (Path.GetFileName(command[0]), command[1..]) switch
        {
            ("ip" or "nmcli", _) when Lan is not null => Lan.Answer(string.Join(' ', command), isElevated),
            ("stat", _) => SudoStatus,
            ("id", ["-u"]) => new ProcessOutput(0, "1000\n"),
            ("id", _) => new ProcessOutput(0, _done.Contains("usermod") ? "1000 990\n" : "1000\n"),
            ("getent", ["passwd", _]) => new ProcessOutput(0, "example:x:1000:1000::/home/example:/bin/bash\n"),
            ("getent", _) => new ProcessOutput(0, "render:x:990:\n"),
            ("ufw", ["status"]) => new ProcessOutput(0, "Status: active\n" + FirstRow + "\n" + (_done.Contains("ufw") ? "8443/tcp ALLOW Anywhere\n" : string.Empty)),
            ("dconf", ["read", _]) => new ProcessOutput(0, _done.Contains("dconf") ? "5\n" : "\n"),
            ("systemctl", ["--user", "show", ..]) => new ProcessOutput(
                0, $"LoadState=loaded\nUnitFileState={(_done.Contains("systemctl") ? "enabled" : "disabled")}\nActiveState=active\nNeedDaemonReload=no\n"),
            ("systemctl", ["--user", "daemon-reload"]) => new ProcessOutput(0, string.Empty),
            ("podman", _) => new ProcessOutput(0, """
                [{ "Name": "example", "URI": "ssh://example@127.0.0.1:22/run/user/1234/podman/podman.sock", "Identity": "/example/id_example", "IsMachine": false, "Default": true, "ReadWrite": true }]
                """),
            (var name and ("usermod" or "ufw" or "dconf" or "systemctl"), _) => Change(name),
            _ => throw new InvalidOperationException($"The host got {string.Join(' ', command)}."),
        };
    }

    private ProcessOutput Change(string name)
    {
        Changing(name);
        if (Fails(name))
        {
            return new ProcessOutput(1, string.Empty, "refused");
        }

        Changes.Add(name);
        _done.Add(name);
        return new ProcessOutput(0, string.Empty);
    }
}
