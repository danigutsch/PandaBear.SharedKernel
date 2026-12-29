using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Test helpers for the <c>baseline</c> commands.</summary>
internal static class BaselineTestOperations
{
    /// <summary>A baseline that manages one profile file, one profile file under a nested path, and one sourced file.</summary>
    public const string Configuration = """
        {
          "version": 1,
          "baseline": {
            "repositoryName": "example-repo",
            "defaultBranch": "trunk",
            "files": [
              { "path": ".gitattributes", "profile": "gitattributes" },
              { "path": "docs/README.md", "profile": "readme" },
              { "path": "CODEOWNERS", "source": ".config/baseline/CODEOWNERS" }
            ]
          }
        }
        """;

    /// <summary>Creates a workspace that holds <paramref name="configuration"/> and the sourced CODEOWNERS template.</summary>
    public static TemporaryRepoConfigWorkspace CreateWorkspace(string configuration = Configuration)
    {
        var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile(".config/sharedkernel-repo.json", configuration);
        workspace.WriteFile(".config/baseline/CODEOWNERS", "* @example-owners\n# default branch: @@defaultBranch@@\n");
        return workspace;
    }

    /// <summary>The template of the file that <see cref="CreateWorkspaceWithOneSourcedFile"/> manages.</summary>
    public const string OneSource = ".config/baseline/source.xml";

    /// <summary>Creates a workspace whose baseline manages one file at <paramref name="path"/>, with <paramref name="source"/> as its template.</summary>
    public static TemporaryRepoConfigWorkspace CreateWorkspaceWithOneSourcedFile(string path, string source)
    {
        var workspace = CreateWorkspace(
            $$"""
            {
              "version": 1,
              "baseline": {
                "repositoryName": "example-repo",
                "defaultBranch": "trunk",
                "files": [
                  { "path": "{{path}}", "source": "{{OneSource}}" }
                ]
              }
            }
            """);
        workspace.WriteFile(OneSource, source);
        return workspace;
    }

    /// <summary>
    /// Runs this test assembly as a child test application on <see cref="BaselineJsonMarkerProbeTests"/> alone, with the
    /// file at <paramref name="configuration"/> in the workspace as its configuration file.
    /// </summary>
    public static async Task<(int ExitCode, string Output, string Error)> RunProbeTest(TemporaryRepoConfigWorkspace workspace, string configuration)
    {
        var startInfo = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("dotnet")) { WorkingDirectory = workspace.RootPath };
        string[] arguments =
        [
            "exec",
            typeof(BaselineJsonMarkerProbeTests).Assembly.Location,
            "--config-file",
            Path.Combine(workspace.RootPath, configuration),
            "--filter-class",
            typeof(BaselineJsonMarkerProbeTests).FullName!,
            "--results-directory",
            Path.Combine(workspace.RootPath, "TestResults"),
        ];
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = await new BoundedProcessRunner(TimeSpan.FromMinutes(5)).Run(startInfo, forward: null, TestContext.Current.CancellationToken);
        return (result.ExitCode, result.StandardOutput, result.StandardError);
    }

    /// <summary>Returns an MSBuild file with one property group that holds <paramref name="properties"/>.</summary>
    public static string PropertiesFile(string properties) => "<Project>\n  <PropertyGroup>" + properties + "</PropertyGroup>\n</Project>\n";

    /// <summary>Asks the SDK's MSBuild for the evaluated values of properties of a project in the workspace.</summary>
    /// <returns>The value of each property by name; the standard output and error fail the assertion when MSBuild fails.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> EvaluateProperties(
        TemporaryRepoConfigWorkspace workspace,
        string project,
        params string[] properties)
    {
        // WHY: With one name MSBuild prints the bare value, so a second name keeps the output JSON for any count.
        using var json = await Evaluate(workspace, project, "-getProperty:" + string.Join(',', properties) + ",MSBuildProjectName");
        var values = json.RootElement.GetProperty("Properties");
        return properties.ToDictionary(static name => name, name => values.GetProperty(name).GetString() ?? string.Empty, StringComparer.Ordinal);
    }

    /// <summary>Asks the SDK's MSBuild for the evaluated items of one type of a project in the workspace.</summary>
    /// <returns>The metadata of each item by name; the standard output and error fail the assertion when MSBuild fails.</returns>
    public static async Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> EvaluateItems(
        TemporaryRepoConfigWorkspace workspace,
        string project,
        string itemType)
    {
        using var json = await Evaluate(workspace, project, "-getItem:" + itemType);
        return
        [
            .. json.RootElement.GetProperty("Items").GetProperty(itemType).EnumerateArray()
                .Select(static item => item.EnumerateObject().ToDictionary(static metadata => metadata.Name, static metadata => metadata.Value.GetString() ?? string.Empty, StringComparer.Ordinal)),
        ];
    }

    private static async Task<JsonDocument> Evaluate(TemporaryRepoConfigWorkspace workspace, string project, string query)
    {
        var startInfo = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("dotnet")) { WorkingDirectory = workspace.RootPath };

        // WHY: The SDK otherwise sends the evaluation to the MSBuild server that every build of the user shares and that outlives the test.
        ProcessEnvironment.DisableBuildServers(startInfo);
        startInfo.Environment["DOTNET_NOLOGO"] = "true";
        foreach (var argument in (string[])["msbuild", project, "-nologo", "-nodeReuse:false", query])
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = await new BoundedProcessRunner(TimeSpan.FromMinutes(5)).Run(startInfo, forward: null, TestContext.Current.CancellationToken);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return JsonDocument.Parse(result.StandardOutput);
    }

    /// <summary>Runs <c>baseline &lt;verb&gt;</c> against the workspace and returns the exit code, output, and error.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(
        TemporaryRepoConfigWorkspace workspace,
        string verb,
        bool force = false)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        List<string> arguments = ["baseline", verb, "--root", workspace.RootPath];
        if (force)
        {
            arguments.Add("--force");
        }

        var exitCode = await RepoConfigToolRunner.Run(arguments, output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }
}
