namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with ufw, whose answers follow from the rows it holds.</summary>
internal sealed class UfwScenario : IDisposable
{
    private readonly TemporaryDirectory _root = new();
    private readonly List<string> _rows = [];
    private bool _active;

    private UfwScenario(bool active, bool ipv6)
    {
        _active = active;
        Runner = ScriptedProcessRunner.Answering(Answer);
        Write("usr/sbin/ufw", string.Empty);
        Write("etc/default/ufw", $"# IPV6=no\nIPV6={(ipv6 ? "yes" : "no")}\n");
        Write("etc/ufw/ufw.conf", $"ENABLED={(active ? "yes" : "no")}\n");
    }

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets what <c>ufw show added</c> prints.</summary>
    public string Added { get; set; } = "Added user rules (see 'ufw status' for running firewall):\n(None)\n";

    /// <summary>Gets or sets the output of adding a rule.</summary>
    public ProcessOutput AddResult { get; set; } = new(0, "Rule added\n");

    /// <summary>Gets the changing commands so far.</summary>
    public string[] Changes =>
        [.. Runner.Runs.Select(static run => string.Join(' ', run.Arguments)).Where(static command => command is not ("status" or "show added"))];

    /// <summary>Creates a host with ufw enabled and the given rows of <c>ufw status</c>.</summary>
    public static UfwScenario Active(bool ipv6, params string[] rows)
    {
        UfwScenario scenario = new(active: true, ipv6);
        scenario._rows.AddRange(rows);
        return scenario;
    }

    /// <summary>Creates a host with ufw disabled.</summary>
    public static UfwScenario Inactive() => new(active: false, ipv6: false);

    /// <summary>Creates the step for this host.</summary>
    public UfwStep Step(params UfwRule[] rules) => new(new UfwDeclaration(rules), Runner) { SystemRoot = _root.Path, GuestBridge = GuestBridge };

    /// <summary>Gets or sets the bridge of the declared guest.</summary>
    public string? GuestBridge { get; set; }

    /// <summary>Writes a file of the system.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Combine(_root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Removes a file of the system.</summary>
    public void Remove(string path) => File.Delete(Path.Combine(_root.Path, path));

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/sbin/ufw");
        switch (run.Arguments)
        {
            case ["status"]:
                return new ProcessOutput(0, _active
                    ? "Status: active\n\nTo                         Action      From\n--                         ------      ----\n" + string.Join('\n', _rows) + "\n"
                    : "Status: inactive\n");
            case ["show", "added"]:
                return new ProcessOutput(0, Added);
            case ["--force", "enable"]:
                _active = true;
                Write("etc/ufw/ufw.conf", "ENABLED=yes\n");
                return new ProcessOutput(0, "Firewall is active and enabled on system startup\n");
            case [var action, var port]:
                if (AddResult.ExitCode == 0)
                {
                    _rows.Add($"{port}   {action.ToUpperInvariant()}   Anywhere");
                    _rows.Add($"{port} (v6)   {action.ToUpperInvariant()}   Anywhere (v6)");
                }

                return AddResult;
            case [var action, "from", var source, "to", "any", "port", var port, "proto", var protocol]:
                _rows.Add($"{port}/{protocol}   {action.ToUpperInvariant()}   {source}");
                return AddResult;
            default:
                throw new InvalidOperationException($"ufw got {string.Join(' ', run.Arguments)}.");
        }
    }
}
