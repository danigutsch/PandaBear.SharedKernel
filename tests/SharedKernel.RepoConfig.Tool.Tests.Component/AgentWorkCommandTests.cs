using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests what a new repository gets so that coding agents can work on its issues.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class AgentWorkCommandTests
{
    private const string Image = "registry.example/sdk:1@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly string[] Selection = ["--language", "dotnet", "--feature", "readme", "--feature", "agent-work"];

    [Fact]
    public async Task The_settings_are_valid_and_name_the_image_of_the_caller()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, [.. Selection, "--agent-image", Image, "--force"]);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        var settings = await AgentConfigurationFile.Read(workspace.RootPath, TestContext.Current.CancellationToken);
        settings.Image.ShouldBe(Image);
        settings.Setup.ShouldHaveSingleItem().ShouldBe(["dotnet", "restore", "--locked-mode"]);
        settings.Test.ShouldBe(["dotnet", "test", "--no-restore"]);
        settings.TestPaths.ShouldBe(["tests"]);
        settings.Checks.ShouldHaveSingleItem().Command.ShouldBe(["dotnet", "format", "--verify-no-changes", "--no-restore"]);
    }

    [Fact]
    public async Task The_labels_are_ready_to_be_synchronized()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        await Run(workspace, [.. Selection, "--agent-image", Image, "--force"]);
        var verification = await BaselineVerify(workspace);

        // Assert
        var configuration = workspace.ReadFile(".config/sharedkernel-repo.json");
        WorkItemLabels.All.ShouldAllSatisfy(label => configuration.ShouldContain($"\"{label.Name}\"", StringComparison.Ordinal));
        verification.ExitCode.ShouldBe(0, verification.Error);
    }

    [Theory]
    [InlineData("github", ".github/ISSUE_TEMPLATE/agent-task.yml", "\ndescription: ")]
    [InlineData("forgejo", ".forgejo/ISSUE_TEMPLATE/agent-task.yml", "\nabout: ")]
    public async Task A_forge_gets_a_form_whose_issues_meet_the_standard(string forge, string path, string description)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, [.. Selection, "--agent-image", Image, "--forge", forge, "--force"]);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        var form = workspace.ReadFile(path);
        form.ShouldContain(description, StringComparison.Ordinal);
        form.ShouldContain("label: Goal\n", StringComparison.Ordinal);
        form.ShouldContain("label: Acceptance criteria\n", StringComparison.Ordinal);
        form.ShouldContain("value: \"- [ ] \"\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_feature_there_is_no_form_and_no_label()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        await Run(workspace, "--feature", "readme", "--forge", "github", "--force");

        // Assert
        workspace.FileExists(".github/ISSUE_TEMPLATE/bug.yml").ShouldBeTrue();
        workspace.FileExists(".github/ISSUE_TEMPLATE/agent-task.yml").ShouldBeFalse();
        workspace.ReadFile(".config/sharedkernel-repo.json").ShouldNotContain("labels", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("registry.example/sdk:1")]
    public async Task An_image_without_a_digest_is_refused(string? image)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        string[] option = image is null ? [] : ["--agent-image", image];

        // Act
        var creation = await Run(workspace, [.. Selection, .. option, "--force"]);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("--agent-image", StringComparison.Ordinal);
        workspace.FileExists("README.md").ShouldBeFalse();
    }

    [Fact]
    public async Task An_image_without_the_feature_is_refused()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--agent-image", Image, "--force");

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("agent-work", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Drift_compares_the_settings_with_the_same_image()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        await Run(workspace, [.. Selection, "--agent-image", Image, "--force"]);

        // Act
        var same = await SeedDrift(workspace, "--feature", "agent-work", "--agent-image", Image);
        var other = await SeedDrift(workspace, "--feature", "agent-work", "--agent-image", Image.Replace("sdk:1", "sdk:2", StringComparison.Ordinal));

        // Assert
        same.ExitCode.ShouldBe(0, same.Error);
        other.ExitCode.ShouldBe(1);
        other.Output.ShouldContain("different: .config/sharedkernel-agents.json", StringComparison.Ordinal);
    }
}
