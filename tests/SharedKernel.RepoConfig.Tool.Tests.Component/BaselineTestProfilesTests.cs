using System.Text.Json;
using static SharedKernel.RepoConfig.Tool.Tests.Component.BaselineTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests the profiles of the <c>baseline</c> commands for test projects: the settings file that the entry file of the
/// tests folder imports and the <c>testconfig.json</c> that it links into every test project.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class BaselineTestProfilesTests
{
    private const string Project = "tests/App.Tests/App.Tests.csproj";
    private const string EntryPath = "tests/Directory.Build.props";
    private const string PropsPath = "tests/msbuild/10-tests.props";
    private const string ConfigurationPath = "tests/testconfig.json";
    private const string RunnerProperty = "UseMicrosoftTestingPlatformRunner";
    private const string FailedVerification = "Repository baseline verification failed:\n";

    private const string Configuration = $$"""
        {
          "version": 1,
          "baseline": {
            "repositoryName": "example-repo",
            "files": [
              { "path": "{{EntryPath}}", "profile": "msbuild-entry-props" },
              { "path": "{{PropsPath}}", "profile": "test-props" },
              { "path": "{{ConfigurationPath}}", "profile": "test-config" }
            ]
          }
        }
        """;

    [Fact]
    public async Task MSBuild_gives_a_test_project_the_runner_and_the_shared_testconfig_file()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);
        workspace.WriteFile(Project, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        var applied = await Run(workspace, "apply", force: true);

        // Act
        var properties = await EvaluateProperties(workspace, Project, RunnerProperty);
        var content = await EvaluateItems(workspace, Project, "Content");
        var verification = await Run(workspace, "verify");

        // Assert
        applied.Error.ShouldBe(string.Empty);
        properties[RunnerProperty].ShouldBe("true");
        var linked = content.ShouldHaveSingleItem();
        linked["FullPath"].ShouldBe(Path.Combine(workspace.RootPath, "tests", "testconfig.json"), "Every test project shares the one file.");
        linked["Link"].ShouldBe("testconfig.json", "The platform looks for this name beside the test application.");
        linked["CopyToOutputDirectory"].ShouldBe("PreserveNewest");
        verification.Error.ShouldBe(string.Empty);
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_repository_adds_and_overrides_settings_in_a_file_of_its_own()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);
        workspace.WriteFile(Project, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        workspace.WriteFile("tests/msbuild/50-own.props", PropertiesFile($"<{RunnerProperty}>false</{RunnerProperty}><OutputType>Exe</OutputType>"));
        _ = await Run(workspace, "apply", force: true);

        // Act
        var properties = await EvaluateProperties(workspace, Project, RunnerProperty, "OutputType");
        var verification = await Run(workspace, "verify");

        // Assert
        properties[RunnerProperty].ShouldBe("false", "The repository's file is imported after the shared one.");
        properties["OutputType"].ShouldBe("Exe");
        verification.Error.ShouldBe(string.Empty, "The repository's own file is not drift.");
    }

    [Fact]
    public async Task Verify_reports_missing_and_edited_test_files()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);

        // Act
        var missing = await Run(workspace, "verify");
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile(PropsPath, workspace.ReadFile(PropsPath).Replace(">true<", ">false<", StringComparison.Ordinal));
        workspace.WriteFile(ConfigurationPath, workspace.ReadFile(ConfigurationPath).Replace("cobertura", "lcov", StringComparison.Ordinal));
        var edited = await Run(workspace, "verify");

        // Assert
        missing.ExitCode.ShouldBe(1);
        missing.Error.ShouldBe(FailedVerification + $"- {EntryPath}: missing.\n- {PropsPath}: missing.\n- {ConfigurationPath}: missing.\n");
        edited.ExitCode.ShouldBe(1);
        edited.Error.ShouldBe(
            FailedVerification
            + $"- {PropsPath}: was edited after the baseline wrote it.\n"
            + $"- {ConfigurationPath}: was edited after the baseline wrote it.\n");
    }

    [Fact]
    public async Task A_test_application_runs_with_the_testconfig_file_of_the_profile_which_names_no_application()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);
        _ = await Run(workspace, "apply", force: true);

        // Act
        var run = await RunProbeTest(workspace, ConfigurationPath);
        using var settings = JsonDocument.Parse(workspace.ReadFile(ConfigurationPath), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        var coverlet = settings.RootElement.GetProperty("platformOptions").GetProperty("Coverlet");
        var hasInclude = coverlet.TryGetProperty("include", out _);
        var withoutSources = coverlet.GetProperty("excludeAssembliesWithoutSources").GetString();

        // Assert
        run.ExitCode.ShouldBe(0, run.Output + run.Error);
        run.Output.ShouldContain("succeeded: 1", StringComparison.Ordinal);
        hasInclude.ShouldBeFalse("The assemblies of an application are its own setting.");
        withoutSources.ShouldBe("MissingAll", "Without an include filter this keeps the assemblies of packages out of the report.");
    }
}
