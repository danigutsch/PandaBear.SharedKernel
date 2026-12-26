using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>An account with a systemd user manager, whose units change as <c>systemctl</c> is told.</summary>
[SupportedOSPlatform("linux")]
internal sealed class EngineServerScenario : IDisposable
{
    /// <summary>The path of the unit below the home directory.</summary>
    public const string Unit = ".config/systemd/user/sharedkernel-engine.service";

    private readonly HashSet<string> _active = [];
    private readonly HashSet<string> _enabled = [];

    /// <summary>Creates an account without an installed identity.</summary>
    public EngineServerScenario()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
        Listen = Socket + " (Stream)";
    }

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets or sets whether the socket exists: <see langword="null"/> without an entry, and <see langword="false"/> for another file.</summary>
    public bool? SocketEntry { get; set; }

    /// <summary>Gets or sets where the socket unit listens.</summary>
    public string Listen { get; set; }

    /// <summary>Gets or sets the files that change the unit.</summary>
    public string DropIns { get; set; } = string.Empty;

    /// <summary>Gets or sets whether systemd knows the socket unit.</summary>
    public bool HasPodman { get; set; } = true;

    /// <summary>Gets or sets a command that fails.</summary>
    public string? Fails { get; set; }

    /// <summary>Gets or sets whether the process runs as root.</summary>
    public bool IsRoot { get; set; }

    /// <summary>Gets the changing commands so far.</summary>
    public string[] Changes => [.. Runner.Runs.Where(static run => run.Arguments[1] != "show").Select(static run => string.Join(' ', run.Arguments.Skip(1)))];

    private string Runtime => Home.PathOf("run");

    private string Socket => Path.Join(Runtime, "podman", "podman.sock");

    /// <summary>Creates an account with an installed identity.</summary>
    public static EngineServerScenario WithIdentity()
    {
        EngineServerScenario scenario = new();
        scenario.Home.Install(EngineCertificates.Identity(EngineRole.Server));
        return scenario;
    }

    /// <summary>Creates an account whose engine is served.</summary>
    public static async Task<EngineServerScenario> Serving()
    {
        var scenario = WithIdentity();
        var report = await StepRun.Apply(scenario.Step());
        report.IsComplete.ShouldBeTrue(report.Failure());
        return scenario;
    }

    /// <summary>Creates the step.</summary>
    public EngineServerStep Step(EngineDeclaration? declaration = null) => new(declaration ?? EngineCertificates.Declaration, Home.Home, Runtime, Runner)
    {
        IsRoot = IsRoot,
        IsSocket = path => path == Socket ? SocketEntry : null,
    };

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();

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
            Fails = null;
            return new ProcessOutput(1, string.Empty, "Job failed.");
        }

        switch (command)
        {
            case ["enable", "--now", var unit]:
                _enabled.Add(unit);
                Start(unit);
                break;
            case ["enable", var unit]:
                _enabled.Add(unit);
                break;
            case ["restart", var unit]:
                Start(unit);
                break;
        }

        return new ProcessOutput(0, string.Empty);
    }

    private void Start(string unit)
    {
        _active.Add(unit);
        if (unit == "podman.socket")
        {
            SocketEntry ??= true;
        }
    }

    private ProcessOutput Show(string name)
    {
        var isSocket = name == "podman.socket";
        var isLoaded = isSocket ? HasPodman : File.Exists(Home.PathOf(Unit));
        return new ProcessOutput(0, $"""
            LoadState={(isLoaded ? "loaded" : "not-found")}
            UnitFileState={(_enabled.Contains(name) ? "enabled" : "disabled")}
            ActiveState={(_active.Contains(name) ? "active" : "inactive")}
            NeedDaemonReload=no
            FragmentPath={(isLoaded && !isSocket ? Home.PathOf(Unit) : string.Empty)}
            DropInPaths={(isSocket ? string.Empty : DropIns)}
            Listen={(isSocket ? Listen : string.Empty)}
            """);
    }
}
