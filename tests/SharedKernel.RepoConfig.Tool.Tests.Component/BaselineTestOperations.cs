using System.Diagnostics;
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

    /// <summary>Asks the SDK's MSBuild for the evaluated value of one property of a project in the workspace.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> EvaluateProperty(
        TemporaryRepoConfigWorkspace workspace,
        string project,
        string property)
    {
        var startInfo = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("dotnet")) { WorkingDirectory = workspace.RootPath };

        // WHY: The SDK otherwise sends the evaluation to the MSBuild server that every build of the user shares and that outlives the test.
        ProcessEnvironment.DisableBuildServers(startInfo);
        startInfo.Environment["DOTNET_NOLOGO"] = "true";
        foreach (var argument in (string[])["msbuild", project, "-nologo", "-nodeReuse:false", "-getProperty:" + property])
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = await new BoundedProcessRunner(TimeSpan.FromMinutes(5)).Run(startInfo, forward: null, TestContext.Current.CancellationToken);
        return (result.ExitCode, result.StandardOutput, result.StandardError);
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
