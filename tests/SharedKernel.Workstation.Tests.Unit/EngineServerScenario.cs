namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>An account with a systemd user manager, whose units change as <c>systemctl</c> is told.</summary>
internal sealed class EngineServerScenario
{
    /// <summary>The unit that the declaration forbids.</summary>
    public const string Forbidden = "example-relay.service";

    /// <summary>The runtime directory of the account.</summary>
    public const string Runtime = "/run/user/1234";

    /// <summary>The socket of the engine.</summary>
    public const string Socket = Runtime + "/podman/podman.sock";

    private const string Unit = "podman.socket";

    private readonly Dictionary<string, string> _states = new() { [Unit] = "disabled", [Forbidden] = string.Empty };
    private readonly HashSet<string> _active = [];

    /// <summary>Creates an account with Podman, whose engine is not served.</summary>
    public EngineServerScenario() => Runner = ScriptedProcessRunner.Answering(Answer);

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets whether the socket exists: <see langword="null"/> without an entry, and <see langword="false"/> for another file.</summary>
    public bool? SocketEntry { get; set; }

    /// <summary>Gets or sets the lines that tell where the socket unit listens.</summary>
    public string Listen { get; set; } = $"Listen={Socket} (Stream)";

    /// <summary>Gets or sets whether systemd knows the socket unit.</summary>
    public bool HasPodman { get; set; } = true;

    /// <summary>Gets the units that the declaration forbids.</summary>
    public IReadOnlyList<string> ForbiddenUnits { get; init; } = [Forbidden];

    /// <summary>Gets or sets the units that start the forbidden unit, as <c>systemctl</c> prints them.</summary>
    public string Triggers { get; set; } = string.Empty;

    /// <summary>Gets or sets a unit that stays as it is, whatever command is run.</summary>
    public string? Stuck { get; set; }

    /// <summary>Gets or sets a command that fails.</summary>
    public string? Fails { get; set; }

    /// <summary>Gets or sets whether the process runs as root.</summary>
    public bool IsRoot { get; set; }

    /// <summary>Gets the changing commands so far.</summary>
    public string[] Changes => [.. Runner.Runs.Where(static run => run.Arguments[1] != "show").Select(static run => string.Join(' ', run.Arguments.Skip(1)))];

    /// <summary>Creates an account whose engine is served.</summary>
    public static EngineServerScenario Serving() => new EngineServerScenario { SocketEntry = true }.WithUnit(Unit, "enabled", isActive: true);

    /// <summary>Gives a unit its state.</summary>
    public EngineServerScenario WithUnit(string name, string state, bool isActive)
    {
        _states[name] = state;
        if (isActive)
        {
            _active.Add(name);
        }

        return this;
    }

    /// <summary>Creates the step.</summary>
    public EngineServerStep Step() => new(new EngineServerDeclaration(ForbiddenUnits), Runtime, Runner)
    {
        IsRoot = IsRoot,
        IsSocket = path => path == Socket ? SocketEntry : null,
    };

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe("/usr/bin/systemctl");
        run.Arguments[0].ShouldBe("--user");
        string[] command = [.. run.Arguments.Skip(1)];
        if (command is ["show", _, var name])
        {
            return Show(name);
        }

        if (string.Join(' ', command) == Fails)
        {
            return new ProcessOutput(1, string.Empty, "Job failed.");
        }

        var unit = command[^1];
        if (unit != Stuck)
        {
            Change(command[0], unit);
        }

        return new ProcessOutput(0, string.Empty);
    }

    private void Change(string command, string unit)
    {
        if (command == "disable")
        {
            _states[unit] = "disabled";
            _active.Remove(unit);
            return;
        }

        _states[unit] = "enabled";
        _active.Add(unit);
        SocketEntry ??= true;
    }

    private ProcessOutput Show(string name)
    {
        var isKnown = name == Unit ? HasPodman : _states[name].Length > 0;
        return new ProcessOutput(0, $"""
            LoadState={(isKnown ? "loaded" : "not-found")}
            UnitFileState={_states[name]}
            ActiveState={(_active.Contains(name) ? "active" : "inactive")}
            TriggeredBy={(name == Forbidden ? Triggers : string.Empty)}
            {(name == Unit ? Listen : string.Empty)}
            """);
    }
}
