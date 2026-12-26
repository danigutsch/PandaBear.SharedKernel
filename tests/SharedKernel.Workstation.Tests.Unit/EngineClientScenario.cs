using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>An account whose Podman keeps connections as the commands tell it, and which knows the key of the declared server.</summary>
internal sealed class EngineClientScenario : IDisposable
{
    /// <summary>The path of the file with the known servers in the home directory.</summary>
    public const string KnownHosts = ".ssh/known_hosts";

    /// <summary>The path of the SSH configuration in the home directory.</summary>
    public const string Configuration = ".ssh/config";

    /// <summary>The address of the declared connection.</summary>
    public const string Address = "ssh://example@server.example.invalid:2222/run/user/1234/podman/podman.sock";

    private static readonly string Podman = Path.GetFullPath("/example/podman");

    /// <summary>Creates an account without a connection.</summary>
    public EngineClientScenario()
    {
        Runner = ScriptedProcessRunner.Answering(Answer);
        Knows($"{Pin()}\n");
    }

    /// <summary>Gets the home directory, which is temporary.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the path of the declared identity file with the separators of the host. The file does not exist.</summary>
    public string Identity => Path.GetFullPath(Home.PathOf(".ssh/id_example"));

    /// <summary>Gets the command that adds the declared connection.</summary>
    public string Add => $"add --identity {Identity} example {Address}";

    /// <summary>Gets the runner of the account.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the connections of Podman.</summary>
    public JsonArray Connections { get; } = [];

    /// <summary>Gets or sets whether the process has administrator rights.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets or sets what Podman prints instead of its connections.</summary>
    public string? Printed { get; set; }

    /// <summary>Gets or sets what happens after the first list of connections.</summary>
    public Action? AfterFirstList { get; set; }

    /// <summary>Gets the changing commands so far, without <c>system connection</c>.</summary>
    public string[] Changes => [.. Runner.Runs.Where(static run => run.Arguments[2] != "list").Select(static run => string.Join(' ', run.Arguments.Skip(2)))];

    /// <summary>Returns a declaration of the connection.</summary>
    public static EngineClientDeclaration Declaration(string host = "server.example.invalid", bool makeDefault = false) =>
        new("example", "example", host, "/run/user/1234/podman/podman.sock", "~/.ssh/id_example", 2222, makeDefault);

    /// <summary>Returns a line with a synthetic key of a server, by default the declared one.</summary>
    public static string Pin(string host = "[server.example.invalid]:2222") => $"{host} ssh-ed25519 {SshKeys.Ed25519(1)}";

    /// <summary>Replaces the known servers of the account.</summary>
    public EngineClientScenario Knows(string text)
    {
        _ = Home.WithInstalled(KnownHosts, text);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);
            File.SetUnixFileMode(Home.PathOf(KnownHosts), HomeFileModes.OwnerOnly);
        }

        return this;
    }

    /// <summary>Replaces the SSH configuration of the account.</summary>
    public EngineClientScenario Configures(string text)
    {
        _ = Home.WithInstalled(Configuration, text);
        return this;
    }

    /// <summary>Adds a connection, by default the declared one.</summary>
    public EngineClientScenario With(string name = "example", string? uri = Address, string? identity = null, bool isDefault = false, string? changed = null)
    {
        Connections.Add(new JsonObject
        {
            ["Name"] = name,
            ["URI"] = uri,
            [nameof(Identity)] = identity ?? Identity,
            ["IsMachine"] = changed == "machine",
            ["ReadWrite"] = changed != "read-only",
            ["Default"] = isDefault,
            ["Other"] = 1,
        });
        return this;
    }

    /// <summary>Creates the step.</summary>
    public EngineClientStep Step(EngineClientDeclaration? declaration = null) =>
        new(declaration ?? Declaration(), Home.Home, Podman, Runner)
        {
            IsElevated = IsElevated,
            SystemRoot = Home.PathOf("system"),
        };

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        run.FileName.ShouldBe(Podman);
        run.Arguments.Take(2).ShouldBe(["system", "connection"]);
        switch (run.Arguments.Skip(2).ToArray())
        {
            case ["list", "--format", "json"]:
                var printed = Printed ?? Connections.ToJsonString();
                AfterFirstList?.Invoke();
                AfterFirstList = null;
                return new ProcessOutput(0, printed);
            case ["remove", var name]:
                Connections.Remove(Named(name));
                break;
            case ["default", var name]:
                Select(name);
                break;
            case ["add", "--identity", var identity, var name, var uri]:
                _ = With(name, uri, identity, isDefault: Connections.Count == 0);
                break;
            default:
                return new ProcessOutput(125, string.Empty, "unknown command");
        }

        return new ProcessOutput(0, string.Empty);
    }

    private void Select(string name)
    {
        foreach (var connection in Connections)
        {
            connection!["Default"] = (string?)connection["Name"] == name;
        }
    }

    private JsonNode? Named(string name) => Connections.Single(connection => (string?)connection!["Name"] == name);
}
