using static SharedKernel.RepoConfig.Tool.Tests.Component.BaselineTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// Tests that the <c>baseline</c> commands own a <c>testconfig.json</c>, whose marker is a comment line that the test
/// platform accepts.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class BaselineJsonMarkerTests
{
    private const string Marker = "// Managed by sharedkernel-repo baseline (sha256 ";

    private const string Settings = """
        {
          "xUnit": { "diagnosticMessages": false },
          "platformOptions": { "Coverlet": { "format": "cobertura" } }
        }

        """;

    [Theory]
    [InlineData("tests/testconfig.json")]
    [InlineData("tests/App/App.testconfig.json")]
    public async Task Apply_marks_a_testconfig_file_with_a_comment_line_and_verify_accepts_it(string path)
    {
        // Arrange
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Settings);

        // Act
        var (exitCode, _, error) = await Run(workspace, "apply", force: true);
        var verification = await Run(workspace, "verify");

        // Assert
        error.ShouldBe(string.Empty);
        exitCode.ShouldBe(0);
        var written = workspace.ReadFile(path);
        written.ShouldStartWith(Marker, StringComparison.Ordinal);
        written.ShouldEndWith("file.\n" + Settings, StringComparison.Ordinal, "The content follows the marker unchanged.");
        verification.ExitCode.ShouldBe(0, "The applied file is current.");
    }

    [Fact]
    public async Task A_testconfig_file_is_outdated_after_its_source_changed_a_conflict_after_a_hand_edit_and_unmanaged_without_the_marker()
    {
        // Arrange
        const string path = "tests/testconfig.json";
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Settings);
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile(OneSource, Settings.Replace("cobertura", "lcov", StringComparison.Ordinal));

        // Act
        var outdated = await Run(workspace, "apply", force: true);
        workspace.WriteFile(path, workspace.ReadFile(path).Replace("lcov", "json", StringComparison.Ordinal));
        var modified = await Run(workspace, "verify");
        workspace.WriteFile(path, Settings);
        var unmanaged = await Run(workspace, "verify");

        // Assert
        outdated.Output.ShouldContain($"Updated {path}.", StringComparison.Ordinal, "An unedited file follows its source.");
        modified.Error.ShouldBe("Repository baseline verification failed:\n" + $"- {path}: was edited after the baseline wrote it.\n");
        unmanaged.Error.ShouldBe("Repository baseline verification failed:\n" + $"- {path}: exists without the baseline marker.\n");
    }

    [Theory]
    [InlineData("global.json")]
    [InlineData("tests/xunit.runner.json")]
    [InlineData("tests/mytestconfig.json")]
    [InlineData("tests/TESTCONFIG.JSON")]
    [InlineData("tests/testconfig.jsonc")]
    public async Task Baseline_commands_reject_a_JSON_file_whose_reader_is_not_known_to_accept_comments(string path)
    {
        // Arrange
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Settings);

        // Act
        var (exitCode, _, error) = await Run(workspace, "verify");

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldContain("$.baseline.files[0].path", StringComparison.Ordinal);
        error.ShouldContain("testconfig.json", StringComparison.Ordinal, "The message names the JSON files that can be managed.");
    }

    [Fact]
    public async Task A_test_application_runs_with_a_marked_testconfig_file_and_fails_with_one_that_is_not_JSON()
    {
        // Arrange
        const string path = "tests/testconfig.json";
        using var workspace = CreateWorkspaceWithOneSourcedFile(path, Settings);
        _ = await Run(workspace, "apply", force: true);
        workspace.WriteFile("broken/testconfig.json", workspace.ReadFile(path).TrimEnd().TrimEnd('}'));

        // Act
        var marked = await RunProbeTest(workspace, path);
        var broken = await RunProbeTest(workspace, "broken/testconfig.json");

        // Assert
        marked.ExitCode.ShouldBe(0, marked.Output + marked.Error);
        marked.Output.ShouldContain("succeeded: 1", StringComparison.Ordinal, "The one test ran with the marked file as its configuration.");
        broken.ExitCode.ShouldNotBe(0, "The application reads the file it is given, so the marked file was read too.");
    }
}
