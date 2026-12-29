using static SharedKernel.RepoConfig.Tool.Tests.Component.BaselineTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests the entry-file profiles of the <c>baseline</c> commands: a managed <c>Directory.Build.props</c> and
/// <c>Directory.Build.targets</c> that import the files of the <c>msbuild</c> folder beside them.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class BaselineMsBuildFolderTests
{
    private const string Project = "tests/App/App.csproj";

    private const string Configuration = """
        {
          "version": 1,
          "baseline": {
            "repositoryName": "example-repo",
            "files": [
              { "path": "tests/Directory.Build.props", "profile": "msbuild-entry-props" },
              { "path": "tests/Directory.Build.targets", "profile": "msbuild-entry-targets" },
              { "path": "tests/msbuild/10-shared.props", "source": ".config/baseline/shared.props" }
            ]
          }
        }
        """;

    [Fact]
    public async Task MSBuild_reads_the_folder_in_file_name_order_after_the_file_above_and_lets_targets_win()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);
        workspace.WriteFile(".config/baseline/shared.props", PropertiesFile("<FromShared>shared</FromShared><InBoth>shared</InBoth><FromAbove>shared</FromAbove>"));
        workspace.WriteFile("Directory.Build.props", PropertiesFile("<FromAbove>above</FromAbove><OnlyAbove>above</OnlyAbove>"));
        workspace.WriteFile("tests/msbuild/50-own.props", PropertiesFile("<InBoth>own</InBoth><Late>own</Late>"));
        workspace.WriteFile("tests/msbuild/50-own.targets", PropertiesFile("<Late>targets</Late>"));
        workspace.WriteFile(Project, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        var applied = await Run(workspace, "apply", force: true);

        // Act
        var properties = await EvaluateProperties(workspace, Project, "FromShared", "InBoth", "FromAbove", "OnlyAbove", "Late");
        var verification = await Run(workspace, "verify");

        // Assert
        applied.Error.ShouldBe(string.Empty);
        properties["FromShared"].ShouldBe("shared", "A managed file of the folder is imported.");
        properties["InBoth"].ShouldBe("own", "A file with a higher number is imported later and wins.");
        properties["OnlyAbove"].ShouldBe("above", "The entry file imports the file above it.");
        properties["FromAbove"].ShouldBe("shared", "The folder is imported after the file above, so it wins.");
        properties["Late"].ShouldBe("targets", "A targets file is imported after every props file.");
        verification.Error.ShouldBe(string.Empty, "The repository's own files in the folder are not drift.");
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task MSBuild_evaluates_a_project_with_entry_files_at_the_root_and_without_the_folder()
    {
        // Arrange
        using var workspace = CreateWorkspace(
            """{ "version": 1, "baseline": { "repositoryName": "example-repo", "files": [ { "path": "Directory.Build.props", "profile": "msbuild-entry-props" }, { "path": "Directory.Build.targets", "profile": "msbuild-entry-targets" } ] } }""");
        workspace.WriteFile("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><Own>yes</Own></PropertyGroup></Project>\n");
        _ = await Run(workspace, "apply", force: true);

        // Act
        var properties = await EvaluateProperties(workspace, "App/App.csproj", "Own");
        workspace.WriteFile("msbuild/notes.txt", "not imported\n");
        var verification = await Run(workspace, "verify");

        // Assert
        verification.Error.ShouldBe(
            "Repository baseline verification failed:\n"
            + "- msbuild/notes.txt: is not imported; the entry files import only the .props and .targets files directly in msbuild.\n",
            "The folder beside an entry file at the root is checked too.");
        workspace.ReadFile("Directory.Build.props").ShouldContain("msbuild/*.props", StringComparison.Ordinal, "The entry file is written.");
        properties["Own"].ShouldBe("yes");
    }

    [Fact]
    public async Task Verify_reports_a_file_in_the_folder_that_the_entry_files_do_not_import()
    {
        // Arrange
        using var workspace = CreateWorkspace(Configuration);
        workspace.WriteFile(".config/baseline/shared.props", PropertiesFile("<FromShared>shared</FromShared>"));
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile("tests/msbuild/50-own.prop", PropertiesFile("<Own>lost</Own>"));
        workspace.WriteFile("tests/msbuild/60-own.props", PropertiesFile("<Own>kept</Own>"));
        workspace.WriteFile("tests/msbuild/nested/70-own.props", PropertiesFile("<Own>lost</Own>"));

        // Act
        var (exitCode, output, error) = await Run(workspace, "verify");

        // Assert
        exitCode.ShouldBe(1);
        output.ShouldBe(string.Empty);
        error.ShouldBe(
            "Repository baseline verification failed:\n"
            + "- tests/msbuild/50-own.prop: is not imported; the entry files import only the .props and .targets files directly in tests/msbuild.\n"
            + "- tests/msbuild/nested: is not imported; the entry files import only the .props and .targets files directly in tests/msbuild.\n");
    }

    [Fact]
    public async Task Verify_reports_a_targets_file_in_the_folder_when_only_the_props_entry_file_is_managed()
    {
        // Arrange
        using var workspace = CreateWorkspace(
            """{ "version": 1, "baseline": { "repositoryName": "example-repo", "files": [ { "path": "tests/Directory.Build.props", "profile": "msbuild-entry-props" } ] } }""");
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile("tests/msbuild/50-own.targets", PropertiesFile("<Own>lost</Own>"));

        // Act
        var (exitCode, _, error) = await Run(workspace, "verify");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldBe(
            "Repository baseline verification failed:\n"
            + "- tests/msbuild/50-own.targets: is not imported; the entry file imports only the .props files directly in tests/msbuild.\n");
    }
}
