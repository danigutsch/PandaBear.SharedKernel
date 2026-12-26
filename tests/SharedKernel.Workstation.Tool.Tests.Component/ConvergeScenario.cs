namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Runs <c>converge</c> on a Linux host that differs from every section that it is given, and that changes as its programs are told.</summary>
internal sealed class ConvergeScenario : IDisposable
{
    /// <summary>One copied file.</summary>
    public const string HomeFiles = """ "homeFiles": { "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed" }] } """;

    /// <summary>One group of the account, which root changes.</summary>
    public const string Account = """ "account": { "groups": ["render"] } """;

    /// <summary>One ufw rule, which only root can read.</summary>
    public const string Ufw = """ "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """;

    /// <summary>One dconf key.</summary>
    public const string Dconf = """ "dconf": { "settings": { "/org/example/size": "5" } } """;

    /// <summary>One systemd user unit.</summary>
    public const string UserUnits = """ "userUnits": { "units": ["example.timer"] } """;

    /// <summary>One Podman connection.</summary>
    public const string EngineClient = """
        "engine": { "client": {
          "connection": "example", "user": "example", "host": "server.example.invalid",
          "socketPath": "/run/user/1234/podman/podman.sock", "identityFile": "/example/id_example"
        } }
        """;

    private readonly HashSet<string> _done = [];

    /// <summary>Creates a host for the sections.</summary>
    public ConvergeScenario(params string[] sections)
    {
        Harness = new WorkstationHarness(string.Join(',', sections), Answer);
        Harness.Write("tool.conf", "example");
        Harness.Write("usr/bin/dconf", string.Empty);
        Harness.Write("usr/sbin/ufw", string.Empty);
        Harness.Write("etc/default/ufw", "IPV6=no\n");
        Harness.Write("etc/ufw/ufw.conf", "ENABLED=yes\n");
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets or sets what happens when a program changes the host, before the change.</summary>
    public Action<string> Changing { get; set; } = static _ => { };

    /// <summary>Gets or sets what decides that a change fails.</summary>
    public Func<string, bool> Fails { get; set; } = static _ => false;

    /// <summary>Gets or sets the answer of <c>sudo -k</c>.</summary>
    public ProcessOutput Forgotten { get; set; } = new(0, string.Empty);

    /// <summary>Gets the changes in order, by the name of the program that made them.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets the copied file.</summary>
    public string HomeFile => Path.Join(Harness.Root, "new/tool.conf");

    /// <summary>Runs <c>converge plan</c>.</summary>
    public async Task<CommandRun> Plan(params string[] options) => await Harness.Run(["converge", "plan", .. options]);

    /// <summary>Runs <c>converge apply</c>.</summary>
    public async Task<CommandRun> Apply(params string[] options) => await Harness.Run(["converge", "apply", .. options]);

    /// <summary>Returns the summary of a run: the name of each section and its outcome, in the order of the lines.</summary>
    public static string[] Outcomes(CommandRun run)
    {
        const string prefix = "converge: ";
        return
        [
            .. run.Output.Split('\n')
                .Where(static line => line.StartsWith(prefix, StringComparison.Ordinal))
                .Select(static line => line[prefix.Length..]),
        ];
    }

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.FileName != "/usr/bin/sudo")
        {
            return Program([run.FileName, .. run.Arguments]);
        }

        return run.Arguments is ["-k"]
            ? Forgotten
            : Program([.. run.Arguments.SkipWhile(static argument => argument != "-i").Skip(1).SkipWhile(static argument => !argument.StartsWith('/', StringComparison.Ordinal))]);
    }

    private ProcessOutput Program(string[] command) => (Path.GetFileName(command[0]), command[1..]) switch
    {
        ("stat", _) => new ProcessOutput(0, "81ed\n"),
        ("id", ["-u"]) => new ProcessOutput(0, "1000\n"),
        ("id", _) => new ProcessOutput(0, _done.Contains("usermod") ? "1000 990\n" : "1000\n"),
        ("getent", ["passwd", _]) => new ProcessOutput(0, "example:x:1000:1000::/home/example:/bin/bash\n"),
        ("getent", _) => new ProcessOutput(0, "render:x:990:\n"),
        ("ufw", ["status"]) => new ProcessOutput(0, "Status: active\n" + (_done.Contains("ufw") ? "8443/tcp ALLOW Anywhere\n" : string.Empty)),
        ("dconf", ["read", _]) => new ProcessOutput(0, _done.Contains("dconf") ? "5\n" : "\n"),
        ("systemctl", ["--user", "show", ..]) => new ProcessOutput(
            0, $"LoadState=loaded\nUnitFileState={(_done.Contains("systemctl") ? "enabled" : "disabled")}\nActiveState=active\nNeedDaemonReload=no\n"),
        ("systemctl", ["--user", "daemon-reload"]) => new ProcessOutput(0, string.Empty),
        ("podman", _) => new ProcessOutput(0, """
            [{ "Name": "example", "URI": "ssh://example@server.example.invalid:22/run/user/1234/podman/podman.sock", "Identity": "/example/id_example", "IsMachine": false, "Default": true, "ReadWrite": true }]
            """),
        (var name and ("usermod" or "ufw" or "dconf" or "systemctl"), _) => Change(name),
        _ => throw new InvalidOperationException($"The host got {string.Join(' ', command)}."),
    };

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
