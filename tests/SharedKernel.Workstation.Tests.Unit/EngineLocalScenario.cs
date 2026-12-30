namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host whose service account offers an engine to a group, with a Docker CLI that has a Compose plugin.</summary>
internal sealed class EngineLocalScenario
{
    /// <summary>The Compose plugin of the account.</summary>
    public const string Plugin = Home + "/.docker/cli-plugins/docker-compose";

    private const string Home = "/home/example";
    private const string Docker = "/opt/example/bin/docker";
    private const string Socket = "/var/run/example.sock";

    /// <summary>Creates a host that has what the declaration says.</summary>
    public EngineLocalScenario() => Runner = ScriptedProcessRunner.Answering(Answer);

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets what <c>stat</c> prints for the socket.</summary>
    public string Status { get; init; } = "socket|engine|engine-users|660";

    /// <summary>Gets what the Docker CLI prints for its plugins.</summary>
    public string Plugins { get; init; } = Compose(Plugin, "v2.39.4");

    /// <summary>Gets whether the engine answers.</summary>
    public bool Answers { get; init; } = true;

    /// <summary>Gets whether the host is Linux and not macOS.</summary>
    public bool IsLinux { get; init; } = true;

    /// <summary>Gets whether the process runs as root.</summary>
    public bool IsElevated { get; init; }

    /// <summary>Returns the list of the Docker CLI with the Compose plugin after another one.</summary>
    public static string Compose(string path, string version) =>
        $$"""[{"Name":"buildx","Version":"v0.1.0","Path":"/opt/example/docker-buildx"},{"Name":"compose","Version":"{{version}}","Path":"{{path}}"}]""";

    /// <summary>Gets whether the account owns its home directory.</summary>
    public bool OwnsHome { get; init; } = true;

    /// <summary>Gets what follows the home directory in <c>HOME</c>.</summary>
    public string HomeSuffix { get; init; } = string.Empty;

    /// <summary>Creates the step.</summary>
    public EngineLocalStep Step() => new(
        new EngineLocalDeclaration(Docker, Socket, "engine", "engine-users", "660", "~/.docker/cli-plugins/docker-compose", "2.18"), Home + HomeSuffix, IsLinux, Runner)
    {
        IsElevated = IsElevated,
        IsOwned = _ => OwnsHome,
    };

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.FileName == "/usr/bin/stat")
        {
            run.Arguments.ShouldBe(IsLinux ? ["-c", "%F|%U|%G|%a", Socket] : ["-f", "%HT|%Su|%Sg|%Lp", Socket]);
            return new ProcessOutput(0, Status + "\n");
        }

        run.FileName.ShouldBe(Docker);
        run.Arguments.Take(4).ShouldBe(["--config", Home + "/.docker", "--host", "unix://" + Socket]);
        return run.Arguments[4] == "info" ? new ProcessOutput(0, Plugins + "\n")
            : Answers ? new ProcessOutput(0, "5.7.0\n")
            : new ProcessOutput(1, string.Empty, "Cannot connect to the engine.\n");
    }
}
