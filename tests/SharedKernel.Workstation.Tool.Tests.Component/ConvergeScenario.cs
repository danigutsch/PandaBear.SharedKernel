namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Runs <c>converge</c> on a Linux host that differs from every section that it is given, and that changes as its programs are told.</summary>
internal sealed class ConvergeScenario : IDisposable
{
    /// <summary>One copied file.</summary>
    public const string HomeFiles = """ "homeFiles": { "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed" }] } """;

    /// <summary>One ufw rule, which only root can read.</summary>
    public const string Ufw = """ "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """;

    /// <summary>One dconf key.</summary>
    public const string Dconf = """ "dconf": { "settings": { "/org/example/size": "5" } } """;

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
        ("ufw", ["status"]) => new ProcessOutput(0, "Status: active\n" + (_done.Contains("ufw") ? "8443/tcp ALLOW Anywhere\n" : string.Empty)),
        ("dconf", ["read", _]) => new ProcessOutput(0, _done.Contains("dconf") ? "5\n" : "\n"),
        (var name and ("ufw" or "dconf"), _) => Change(name),
        _ => throw new InvalidOperationException($"The host got {string.Join(' ', command)}."),
    };

    private ProcessOutput Change(string name)
    {
        Changing(name);
        if (Fails(name))
        {
            return new ProcessOutput(1, string.Empty, "refused");
        }

        _done.Add(name);
        return new ProcessOutput(0, string.Empty);
    }
}
