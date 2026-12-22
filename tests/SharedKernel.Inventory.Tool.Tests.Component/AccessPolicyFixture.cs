using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a declaration and the files next to it into a private directory, runs an <c>access-policy</c> command and returns results that name the paths that no transcript may disclose.</summary>
internal sealed class AccessPolicyFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes a fixture whose directory already holds the pin files and the standby template.</summary>
    public AccessPolicyFixture()
    {
        Write("compose/probe.json", AccessPolicySites.ProbeCompose);
        Write("compose/resolver.json", AccessPolicySites.ResolverCompose);
        Write("launchd/daemon.plist", AccessPolicySites.DaemonPlist);
    }

    /// <summary>Gets the directory that holds the declaration and its files.</summary>
    public string Directory => directory.Path;

    /// <summary>Writes a file below the fixture's directory.</summary>
    /// <param name="name">The relative path, with <c>/</c> separators.</param>
    /// <param name="content">The text.</param>
    public void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Runs <c>access-policy apps verify</c> on a declaration and an observation.</summary>
    public async Task<ScreenedRun> Apps(JsonObject declaration, JsonObject observation)
        => await Run("apps", declaration, observation);

    /// <summary>Runs <c>access-policy standby verify</c> on a declaration and an observation.</summary>
    public async Task<ScreenedRun> Standby(JsonObject declaration, JsonObject observation)
        => await Run("standby", declaration, observation);

    /// <summary>Runs <c>access-policy &lt;group&gt; verify</c> on declaration text and the observation text that it references.</summary>
    /// <param name="group"><c>apps</c> or <c>standby</c>.</param>
    /// <param name="declaration">The text of the declaration.</param>
    /// <param name="observation">The text of <c>observed.json</c>.</param>
    public async Task<ScreenedRun> RunText(string group, string declaration, string observation)
    {
        Write("private-policy.yml", declaration);
        Write("observed.json", observation);
        var result = await Invoke("access-policy", group, "verify", "--site", Path.Join(directory.Path, "private-policy.yml"));
        return Screened(result);
    }

    /// <summary>Runs any command line, replacing nothing, and checks the transcript.</summary>
    public async Task<ScreenedRun> Raw(params string[] args)
    {
        var result = await Invoke(args);
        return Screened(result);
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();

    private async Task<ScreenedRun> Run(string group, JsonObject declaration, JsonObject observation)
        => await RunText(group, YamlWriter.Write(declaration), observation.ToJsonString());

    private ScreenedRun Screened(CommandRun result)
    {
        var transcript = result.Output + result.Error;
        return new ScreenedRun(result.ExitCode, transcript, string.Empty, new Screening([transcript], [directory.Path, "private-"]));
    }
}
