namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A systemd user manager that answers <c>systemctl --user</c> from the properties of its units.</summary>
internal sealed class FakeUserManager
{
    /// <summary>The properties of a unit that needs no change.</summary>
    public const string Running = "LoadState=loaded\nUnitFileState=enabled\nActiveState=active\nNeedDaemonReload=no";

    private readonly Dictionary<string, string> _units = new(StringComparer.Ordinal);

    /// <summary>Creates a manager without units.</summary>
    public FakeUserManager()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
    }

    /// <summary>Gets the runner of the manager.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets what the manager does on a reload; it loads every changed file by default.</summary>
    public Action<Dictionary<string, string>> OnReload { get; set; } = static units =>
    {
        foreach (var name in units.Keys.ToArray())
        {
            units[name] = units[name].Replace("NeedDaemonReload=yes", "NeedDaemonReload=no", StringComparison.Ordinal);
        }
    };

    /// <summary>Gets or sets the output of a start.</summary>
    public ProcessOutput Start { get; set; } = new(0, string.Empty);

    /// <summary>Gets the changing commands so far.</summary>
    public string[] Changes => [.. Runner.Runs.Select(static run => string.Join(' ', run.Arguments.Skip(1))).Where(static command => !command.StartsWith("show ", StringComparison.Ordinal))];

    /// <summary>Adds a unit.</summary>
    public FakeUserManager With(string name, string properties)
    {
        _units[name] = properties;
        return this;
    }

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/bin/systemctl");
        run.Arguments[0].ShouldBe("--user");
        switch (run.Arguments[1])
        {
            case "show":
                return _units.TryGetValue(run.Arguments[^1], out var properties)
                    ? new ProcessOutput(0, properties)
                    : new ProcessOutput(1, "LoadState=not-found\nActiveState=inactive\nUnitFileState=\nNeedDaemonReload=no");
            case "daemon-reload":
                OnReload(_units);
                return new ProcessOutput(0, string.Empty);
            default:
                if (Start.ExitCode == 0)
                {
                    _units[run.Arguments[^1]] = Running;
                }

                return Start;
        }
    }
}
