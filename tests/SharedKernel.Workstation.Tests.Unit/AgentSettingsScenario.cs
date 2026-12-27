using System.Runtime.Versioning;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A home directory with repositories below <c>repos</c>, and one settings file of an agent.</summary>
/// <param name="kind">The kind of the settings file.</param>
/// <param name="target">The settings file below the home directory.</param>
internal sealed class AgentSettingsScenario(string kind, string target = AgentSettingsScenario.Target) : IDisposable
{
    /// <summary>The usual settings file below the home directory.</summary>
    public const string Target = ".agent/settings";

    /// <summary>The file that names a host, below the home directory.</summary>
    public const string HostFile = ".config/example/agent-host";

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets a source with the list <c>network.domains</c> of a public host and the one of <see cref="HostFile"/>.</summary>
    public string NetworkSource
    {
        get
        {
            const string Members = """{"network":{"domains":["public.example.test",{"$host":".config/example/agent-host"}]}}""";
            return kind == "json-settings" ? $$"""{"set":{{Members}} }""" : Members;
        }
    }

    /// <summary>Gets installed settings whose list <c>network.domains</c> has both hosts.</summary>
    public string InstalledNetwork => kind == "json-settings"
        ? """{"network":{"domains":["public.example.test", "forge.example.test"]}}"""
        : "[network]\ndomains = [\"public.example.test\", \"forge.example.test\"]\n";

    /// <summary>Writes the declared settings.</summary>
    public AgentSettingsScenario Declaring(string source)
    {
        Home.WithSource("source", source);
        return this;
    }

    /// <summary>Writes the installed settings.</summary>
    public AgentSettingsScenario WithInstalled(string content)
    {
        Home.WithInstalled(target, content);
        return this;
    }

    /// <summary>Writes the bytes of the installed settings.</summary>
    public AgentSettingsScenario WithInstalled(byte[] content)
    {
        WithInstalled(string.Empty);
        File.WriteAllBytes(Home.PathOf(target), content);
        return this;
    }

    /// <summary>Creates a repository with a Git directory, its configuration, and its hooks.</summary>
    /// <returns>The path of the repository.</returns>
    public string Repository(string name)
    {
        Home.WithInstalled($"{name}/.git/config", string.Empty);
        Directory.CreateDirectory(Path.Join(Home.PathOf(name), ".git", "hooks"));
        return Resolved(name);
    }

    /// <summary>Writes the file that names a host.</summary>
    [UnsupportedOSPlatform("windows")]
    public AgentSettingsScenario WithHost(string content, UnixFileMode mode = HomeFileModes.OwnerOnly)
    {
        Home.WithInstalled(HostFile, content, mode);
        return this;
    }

    /// <summary>Creates the step with the variable <c>repositories</c>.</summary>
    public HomeFilesStep Step() => Home.Step(new HomeFilesDeclaration(
        [new HomeFile("source", target, kind)], new Dictionary<string, string> { ["repositories"] = "repos" }));

    /// <summary>Applies the step and returns the settings.</summary>
    public async Task<string> Apply()
    {
        var report = await StepRun.Apply(Step());
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        return Home.Installed(target);
    }

    /// <summary>Applies the step and returns the settings as JSON.</summary>
    public async Task<JsonNode> ApplyJson() => JsonNode.Parse(await Apply()).ShouldNotBeNull();

    /// <summary>Returns the entries of a list of texts.</summary>
    public static string[] Texts(JsonNode? array) => [.. array.ShouldNotBeNull().AsArray().Select(static entry => entry!.GetValue<string>())];

    /// <summary>Returns the path of an entry with the separators of the system.</summary>
    public string Resolved(string name) => Path.GetFullPath(Home.PathOf(name));

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();
}
