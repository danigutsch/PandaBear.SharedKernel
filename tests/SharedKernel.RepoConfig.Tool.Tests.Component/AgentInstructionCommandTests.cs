using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the opt-in Claude Code import of the shared repository instructions.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class AgentInstructionCommandTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Selected_instructions_create_one_shared_seed_and_one_portable_import(bool alsoSelectAgents)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        string[] selection = alsoSelectAgents
            ? ["--feature", "agents", "--feature", "claude-instructions"]
            : ["--feature", "claude-instructions"];

        // Act
        var preview = await Run(workspace, ["--feature", "readme", .. selection]);
        bool previewWroteFiles = workspace.FileExists("AGENTS.md") || workspace.FileExists("CLAUDE.md");
        var creation = await Run(workspace, ["--feature", "readme", .. selection, "--force"]);
        var current = await SeedDrift(workspace, selection);

        // Assert
        preview.ExitCode.ShouldBe(0, preview.Error);
        preview.Output.ShouldContain("preview: would create CLAUDE.md.", StringComparison.Ordinal);
        previewWroteFiles.ShouldBeFalse();
        creation.ExitCode.ShouldBe(0, creation.Error);
        workspace.ReadFile("AGENTS.md").ShouldContain("# Agent instructions", StringComparison.Ordinal);
        workspace.ReadFile("CLAUDE.md").ShouldBe("@AGENTS.md\n");
        new FileInfo(Path.Combine(workspace.RootPath, "CLAUDE.md")).LinkTarget.ShouldBeNull();
        current.ExitCode.ShouldBe(0, current.Error);
        current.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(
            ["current: AGENTS.md", "current: CLAUDE.md"]);
    }

    [Fact]
    public async Task Drift_for_the_import_reports_both_owner_files_and_preserves_them()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile("CLAUDE.md", "@other.md\n");

        // Act
        var drift = await SeedDrift(workspace, "--feature", "claude-instructions");

        // Assert
        drift.ExitCode.ShouldBe(1);
        drift.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).ShouldBe(
            ["missing: AGENTS.md", "different: CLAUDE.md"]);
        workspace.ReadFile("CLAUDE.md").ShouldBe("@other.md\n");
        workspace.FileExists("AGENTS.md").ShouldBeFalse();
    }

    [Fact]
    public async Task Drift_validates_the_implicit_agent_seed_repository_name()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var code = await RepoConfigToolRunner.Run(
            ["seed-drift", "--root", Path.Combine(workspace.RootPath, "invalid name"), "--feature", "claude-instructions"],
            output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);

        // Assert
        code.ShouldBe(1);
        error.ToString().ShouldContain("invalid --name", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AGENTS.md", "CLAUDE.md")]
    [InlineData("CLAUDE.md", "AGENTS.md")]
    public async Task Both_preview_and_apply_refuse_existing_instructions(string existing, string other)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile(existing, "Owner instructions\n");

        // Act
        var preview = await Run(workspace, "--feature", "readme", "--feature", "claude-instructions");
        var creation = await Run(workspace, "--feature", "readme", "--feature", "claude-instructions", "--force");

        // Assert
        preview.ExitCode.ShouldBe(1);
        preview.Error.ShouldContain("conflict: " + existing, StringComparison.Ordinal);
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("conflict: " + existing, StringComparison.Ordinal);
        workspace.ReadFile(existing).ShouldBe("Owner instructions\n");
        workspace.FileExists(other).ShouldBeFalse();
        workspace.FileExists("README.md").ShouldBeFalse();
        workspace.FileExists(".config/sharedkernel-repo.json").ShouldBeFalse();
    }
}
