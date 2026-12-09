using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a declaration and the files next to it into a private directory, runs an <c>access-policy</c> command and keeps the transcript clean of paths.</summary>
internal sealed class AccessPolicyFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes a fixture whose directory already holds the pin files and the standby template.</summary>
    internal AccessPolicyFixture()
    {
        Write("compose/probe.json", AccessPolicySites.ProbeCompose);
        Write("compose/resolver.json", AccessPolicySites.ResolverCompose);
        Write("launchd/daemon.plist", AccessPolicySites.DaemonPlist);
    }

    /// <summary>Gets the directory that holds the declaration and its files.</summary>
    internal string Directory => directory.Path;

    /// <summary>Writes a file below the fixture's directory.</summary>
    /// <param name="name">The relative path, with <c>/</c> separators.</param>
    /// <param name="content">The text.</param>
    internal void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Runs <c>access-policy apps verify</c> on a declaration and an observation.</summary>
    internal async Task<(int ExitCode, string Output)> Apps(JsonObject declaration, JsonObject observation)
        => await Run("apps", declaration, observation);

    /// <summary>Runs <c>access-policy standby verify</c> on a declaration and an observation.</summary>
    internal async Task<(int ExitCode, string Output)> Standby(JsonObject declaration, JsonObject observation)
        => await Run("standby", declaration, observation);

    /// <summary>Runs <c>access-policy &lt;group&gt; verify</c> on declaration text and the observation text that it references.</summary>
    /// <param name="group"><c>apps</c> or <c>standby</c>.</param>
    /// <param name="declaration">The text of the declaration.</param>
    /// <param name="observation">The text of <c>observed.json</c>.</param>
    internal async Task<(int ExitCode, string Output)> RunText(string group, string declaration, string observation)
    {
        Write("private-policy.yml", declaration);
        Write("observed.json", observation);
        var result = await Invoke("access-policy", group, "verify", "--site", Path.Join(directory.Path, "private-policy.yml"));
        return (result.ExitCode, Clean(result.Output + result.Error));
    }

    /// <summary>Runs any command line, replacing nothing, and checks the transcript.</summary>
    internal async Task<(int ExitCode, string Output)> Raw(params string[] args)
    {
        var result = await Invoke(args);
        return (result.ExitCode, Clean(result.Output + result.Error));
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();

    private async Task<(int ExitCode, string Output)> Run(string group, JsonObject declaration, JsonObject observation)
        => await RunText(group, YamlWriter.Write(declaration), observation.ToJsonString());

    private string Clean(string transcript)
    {
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        transcript.ShouldNotContain("private-", StringComparison.Ordinal);
        return transcript;
    }
}
