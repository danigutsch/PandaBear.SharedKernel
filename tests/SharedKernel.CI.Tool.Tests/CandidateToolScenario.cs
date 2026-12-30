using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A consumer whose manifest pins the CI tool, the Results package as a second tool, and a tool of another vendor. Its
/// <c>dotnet</c> keeps the tools as the SDK does, a stored package and a command for each, and installs only what the NuGet
/// configuration of the call offers.
/// </summary>
internal sealed class CandidateToolScenario : IDisposable
{
    /// <summary>The package ID of the CI tool as a manifest spells it.</summary>
    public const string Tool = "pandabear.sharedkernel.ci.tool";

    /// <summary>The package ID of the second tool as a manifest spells it.</summary>
    public const string SecondTool = "pandabear.sharedkernel.results";

    private readonly Dictionary<string, string> _installed = new(StringComparer.Ordinal);
    private readonly FakeReleaseServer _server;

    /// <summary>Creates the consumer without an installed tool.</summary>
    public CandidateToolScenario()
    {
        ToolPath = Path.Combine(Scope.Base, "tools");
        _server = FakeReleaseServer.For(Scope);
        WriteManifest(CandidateStagingScope.Version);
    }

    /// <summary>Gets the roots, the feed, and the pin.</summary>
    public CandidateStagingScope Scope { get; } = new();

    /// <summary>Gets the directory that the tools are installed in.</summary>
    public string ToolPath { get; }

    /// <summary>Gets the changing <c>dotnet tool</c> calls, without the paths of the run.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets the environment of every <c>dotnet</c> call.</summary>
    public List<IDictionary<string, string?>> Environments { get; } = [];

    /// <summary>Gets the requests that reached the release.</summary>
    public string[] Requests => _server.Addresses;

    /// <summary>Gets or sets a value indicating whether an update reports success and installs nothing.</summary>
    public bool UpdateDoesNothing { get; set; }

    /// <summary>Gets or sets the tool whose update fails.</summary>
    public string? FailingTool { get; set; }

    /// <summary>Gets or sets what <c>dotnet tool list</c> prints instead of the installed tools.</summary>
    public string? ListAnswer { get; set; }

    /// <summary>Installs <paramref name="version"/> of the CI tool from other bytes than the pinned ones.</summary>
    public void Install(string version) => Install(Tool, version, "another build"u8.ToArray());

    /// <summary>Installs the pinned package of the CI tool.</summary>
    public void InstallPinned() => Install(Tool, CandidateStagingScope.Version, Scope.Packages[PackageName(Tool)]);

    /// <summary>Deletes the command of the CI tool and leaves it in the store, as an update that was killed does.</summary>
    public void DeleteCommand() => File.Delete(CommandPath(Tool));

    /// <summary>Writes a manifest whose CI tool has <paramref name="version"/>.</summary>
    public void WriteManifest(string version) => WriteManifestText(
        $$"""
        {
          "version": 1,
          "tools": {
            "{{Tool}}": { "version": "{{version}}", "commands": ["ci"] },
            "aspire.cli": { "version": "17.0.1", "commands": ["aspire"] }
          }
        }
        """);

    /// <summary>Writes a manifest that declares the CI tool and then the second tool, both at the pinned version.</summary>
    public void DeclareTwoTools() => WriteManifestText(
        $$"""{ "tools": { "{{Tool}}": { "version": "{{CandidateStagingScope.Version}}" }, "{{SecondTool}}": { "version": "{{CandidateStagingScope.Version}}" } } }""");

    /// <summary>Writes the tool manifest as <paramref name="text"/>.</summary>
    public void WriteManifestText(string text) => File.WriteAllText(Path.Combine(Scope.Root, ".config", "dotnet-tools.json"), text);

    /// <summary>Runs <c>install-candidate-tools</c> from the feed directory with <paramref name="extra"/> arguments.</summary>
    public async Task<CommandRun> Run(CancellationToken ct, params string[] extra) => await RunFrom(["--feed", Scope.Feed], extra, ct);

    /// <summary>Runs <c>install-candidate-tools</c> from the release with <paramref name="extra"/> arguments.</summary>
    public async Task<CommandRun> RunFromRelease(CancellationToken ct, params string[] extra) =>
        await RunFrom(["--repository", CandidateStagingScope.Repository, "--forge", "github"], extra, ct);

    /// <summary>Installs the CI tool through the library, with <paramref name="output"/> as its output.</summary>
    public async Task<bool> Install(TextWriter output, CancellationToken ct)
    {
        var machine = Machine();
        var stager = new CandidateStager(machine, () => _server, CiToolServices.UserAgent);
        return await new CandidateToolInstaller(machine, stager).Install(
            new CandidateToolRequest(
                new CandidateStagingRequest(Scope.Root, Scope.PinPath, null, Scope.Output, Scope.Feed),
                Path.Combine(Scope.Root, ".config", "dotnet-tools.json"),
                ToolPath,
                [],
                Force: true),
            null, output, TextWriter.Null, ct);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _server.Dispose();
        Scope.Dispose();
    }

    private static string PackageName(string tool) =>
        (tool == Tool ? "PandaBear.SharedKernel.CI.Tool." : "PandaBear.SharedKernel.Results.") + CandidateStagingScope.Version + ".nupkg";

    private string CommandPath(string tool) => Path.Combine(ToolPath, tool + ".command");

    private void Install(string tool, string version, byte[] package)
    {
        var store = Directory.CreateDirectory(Path.Combine(ToolPath, ".store", tool, version, tool, version)).FullName;
        File.WriteAllBytes(Path.Combine(store, $"{tool}.{version}.nupkg"), package);
        File.WriteAllText(CommandPath(tool), string.Empty);
        _installed[tool] = version;
    }

    private async Task<CommandRun> RunFrom(string[] source, string[] extra, CancellationToken ct)
    {
        var services = new CiToolServices(
            Machine(), () => _server, CandidateDownloadLimits.Default, static () => throw new InvalidOperationException("No command of these tests calls the API."), static _ => null);
        return await RepositoryToolInvocation.Run(
            Scope.Base,
            ["install-candidate-tools", "--output", Scope.Output, .. source, "--tool-path", ToolPath, "--root", Scope.Root, .. extra],
            services,
            ct);
    }

    private CiMachine Machine() => new(
        new ScriptedProcessRunner((startInfo, _, _) => Task.FromResult(Answer(startInfo))),
        new ExecutableMap(static command => command),
        TimeProvider.System);

    private ProcessOutput Answer(ProcessStartInfo start)
    {
        start.FileName.ShouldBe("dotnet");
        Environments.Add(start.Environment);
        string[] arguments = [.. start.ArgumentList];
        if (arguments is ["tool", "list", "--tool-path", var listed, "--format", "json"])
        {
            listed.ShouldBe(ToolPath);
            return new ProcessOutput(0, ListAnswer ?? JsonSerializer.Serialize(new
            {
                version = 1,
                data = _installed.Select(static tool => new { packageId = tool.Key, version = tool.Value, commands = new[] { tool.Key + ".command" } }),
            }));
        }

        var tool = arguments[2];
        if (arguments is ["tool", "uninstall", _, "--tool-path", _])
        {
            Changes.Add("uninstall " + tool);
            _installed.Remove(tool);
            return new ProcessOutput(0, string.Empty);
        }

        arguments[..2].ShouldBe(["tool", "update"]);
        Changes.Add(string.Join(' ', arguments[1..^1]).Replace(ToolPath, "<tools>", StringComparison.Ordinal));
        if (tool == FailingTool)
        {
            return new ProcessOutput(1, string.Empty, "in use");
        }

        var configuration = arguments[^1];
        Directory.Exists(start.Environment["NUGET_PACKAGES"]).ShouldBeFalse("The package cache starts empty.");

        // WHY: NuGet resolves a relative source against the directory of the configuration.
        var source = XDocument.Load(configuration).Descendants("packageSources").Single().Elements("add").Single().Attribute("value")!.Value;
        var package = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(configuration)!, source, PackageName(tool)));
        if (!UpdateDoesNothing)
        {
            Install(tool, CandidateStagingScope.Version, package);
        }

        return new ProcessOutput(0, string.Empty);
    }
}
