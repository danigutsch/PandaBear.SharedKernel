using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the vendor-neutral repository instructions that every coding agent shares.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class AgentInstructionCommandTests
{
    [Fact]
    public async Task Agent_instructions_create_one_shared_file_and_no_vendor_file()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var preview = await Run(workspace, "--feature", "readme", "--feature", "agents");
        bool previewWroteFiles = workspace.FileExists("AGENTS.md");
        var creation = await Run(workspace, "--feature", "readme", "--feature", "agents", "--force");
        var current = await SeedDrift(workspace, "--feature", "agents");

        // Assert
        preview.ExitCode.ShouldBe(0, preview.Error);
        preview.Output.ShouldContain("preview: would create AGENTS.md.", StringComparison.Ordinal);
        previewWroteFiles.ShouldBeFalse();
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.ReadFile("AGENTS.md").ShouldContain("# Agent instructions", StringComparison.Ordinal);
        workspace.FileExists("CLAUDE.md").ShouldBeFalse();
        current.ExitCode.ShouldBe(0, current.Error);
        current.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(["current: AGENTS.md"]);
    }

    [Fact]
    public async Task A_vendor_specific_instruction_feature_is_unknown()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--feature", "claude-instructions", "--force");

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("claude-instructions", StringComparison.Ordinal);
        workspace.FileExists("README.md").ShouldBeFalse();
        workspace.FileExists("CLAUDE.md").ShouldBeFalse();
    }

    [Fact]
    public async Task An_existing_vendor_file_is_left_alone()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile("CLAUDE.md", "@other.md\n");

        // Act
        var creation = await Run(workspace, "--feature", "readme", "--feature", "agents", "--force");

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.ReadFile("CLAUDE.md").ShouldBe("@other.md\n");
        workspace.FileExists("AGENTS.md").ShouldBeTrue();
    }

    [Fact]
    public async Task Drift_reports_changed_instructions_and_preserves_them()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile("AGENTS.md", "Owner instructions\n");

        // Act
        var drift = await SeedDrift(workspace, "--feature", "agents");

        // Assert
        drift.ExitCode.ShouldBe(1);
        drift.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(["different: AGENTS.md"]);
        workspace.ReadFile("AGENTS.md").ShouldBe("Owner instructions\n");
    }

    [Fact]
    public async Task Drift_validates_the_repository_name_of_the_instructions()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var code = await RepoConfigToolRunner.Run(
            ["seed-drift", "--root", Path.Combine(workspace.RootPath, "invalid name"), "--feature", "agents"],
            output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);

        // Assert
        code.ShouldBe(1);
        error.ToString().ShouldContain("invalid --name", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Both_preview_and_apply_refuse_existing_instructions()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile("AGENTS.md", "Owner instructions\n");

        // Act
        var preview = await Run(workspace, "--feature", "readme", "--feature", "agents");
        var creation = await Run(workspace, "--feature", "readme", "--feature", "agents", "--force");

        // Assert
        preview.ExitCode.ShouldBe(1);
        preview.Error.ShouldContain("conflict: AGENTS.md", StringComparison.Ordinal);
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("conflict: AGENTS.md", StringComparison.Ordinal);
        workspace.ReadFile("AGENTS.md").ShouldBe("Owner instructions\n");
        workspace.FileExists("README.md").ShouldBeFalse();
        workspace.FileExists(".config/sharedkernel-repo.json").ShouldBeFalse();
    }
}
