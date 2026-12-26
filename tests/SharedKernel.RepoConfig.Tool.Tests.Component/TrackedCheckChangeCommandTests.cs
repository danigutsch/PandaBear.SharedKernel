namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises the selection of check lanes by the files that changed since a base commit.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class TrackedCheckChangeCommandTests
{
    private static readonly string DocsLane = TrackedCheckScenario.Lane("docs", "docs/*.md");
    private static readonly string BuildLane = TrackedCheckScenario.Lane("build", "src/*.txt", "*.props", "lib/**");

    [Fact]
    public async Task A_changed_file_selects_its_lane_with_every_tracked_file_and_skips_the_other()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);
        await repository.Commit("docs/guide.md", "changed");

        // Act
        var run = await repository.CheckTracked("--strict", "--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["skip: git (no changed files)", "docs-ran", "docs/guide.md\0docs/index.md\0", "ok: git", "ran 1, skipped 1"]);
        run.Output.ShouldNotContain("build-ran", StringComparison.Ordinal);
        run.Output.ShouldNotContain("run every lane", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Directory.Build.props")]
    [InlineData("lib/nested/code.txt")]
    [InlineData("src/app.txt")]
    public async Task A_declared_input_and_an_input_file_both_select_the_lane(string path)
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);
        await repository.Commit(path, "changed");

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["build-ran", "src/app.txt\0", "ok: git", "skip: git (no changed files)", "ran 1, skipped 1"]);
    }

    [Theory]
    [InlineData("--strict")]
    [InlineData("--config", TrackedCheckRunner.ConfigurationPath)]
    public async Task A_change_that_selects_no_lane_succeeds(params string[] options)
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);
        await repository.Commit("notes.txt", "unrelated");

        // Act
        var run = await repository.CheckTracked(["--base", repository.Base, .. options]);

        // Assert
        run.ShouldSucceed("A skipped lane is a result under --base, also with --strict.");
        run.Output.ShouldMatch(@"^skip: git \(no changed files\)\nskip: git \(no changed files\)\nran 0, skipped 2 in \d+\.\d s\n$");
    }

    [Fact]
    public async Task A_removed_file_selects_its_lane()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);
        await repository.CommitRemoval("docs/index.md");

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["skip: git (no changed files)", "docs-ran", "ran 1, skipped 1"]);
    }

    [Fact]
    public async Task A_renamed_file_selects_the_lanes_of_its_old_and_its_new_path()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(DocsLane, TrackedCheckScenario.Lane("text", "src/*"), TrackedCheckScenario.Lane("config", ".config/*"));
        await repository.CommitRename("docs/index.md", "src/index.txt");

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["docs-ran", "text-ran", "skip: git (no changed files)", "ran 2, skipped 1"]);
    }

    [Theory]
    [InlineData("", "--base is empty")]
    [InlineData("0000000000000000000000000000000000000000", "the base commit cannot be found")]
    [InlineData("1234567890123456789012345678901234567890", "the base commit cannot be found")]
    [InlineData("no-such-branch", "the base commit cannot be found")]
    public async Task A_base_that_is_not_a_commit_runs_every_lane_and_says_why(string value, string reason)
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);

        // Act
        var run = await repository.CheckTracked("--base", value);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder([$"run every lane: {reason}", "build-ran", "docs-ran", "ran 2, skipped 0"]);
    }

    [Fact]
    public async Task A_base_that_cannot_be_compared_runs_every_lane_and_says_why()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);
        await repository.Commit("docs/guide.md", "changed");
        await repository.LoseFileListOfBase();

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["run every lane: the changes since the base cannot be read", "build-ran", "docs-ran", "ran 2, skipped 0"]);
    }

    [Fact]
    public async Task A_changed_configuration_runs_every_lane_and_says_why()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(DocsLane);
        await repository.CommitLanes(BuildLane, DocsLane);

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["run every lane: the check configuration changed", "build-ran", "docs-ran", "ran 2, skipped 0"]);
    }

    [Fact]
    public async Task Without_a_base_an_unchanged_lane_runs()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(BuildLane, DocsLane);

        // Act
        var run = await repository.CheckTracked();

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContainInOrder(["build-ran", "docs-ran", "ran 2, skipped 0"]);
        run.Output.ShouldNotContain("run every lane", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unchanged_lane_without_tracked_files_fails()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(TrackedCheckScenario.Lane("stale", "*.missing"), DocsLane);

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ExitCode.ShouldBe(1, run.Error);
        run.Output.ShouldContainInOrder(["FAIL: git (no tracked files)", "skip: git (no changed files)", "ran 0, skipped 1"]);
    }

    [Fact]
    public async Task Selected_lanes_that_all_lack_their_tool_fail()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes("""{ "pathspec": "docs/*", "command": ["missing-scaffold-check-fixture-tool"] }""");
        await repository.Commit("docs/guide.md", "changed");

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ExitCode.ShouldBe(1, run.Error);
        run.Output.ShouldContainInOrder(["(tool unavailable)", "FAIL: no checks ran", "ran 0, skipped 1"]);
    }

    [Fact]
    public async Task A_bad_pathspec_in_changes_is_a_failed_lane()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(TrackedCheckScenario.Lane("bad", "src/*", ":(unknown-magic)lib"), DocsLane);
        await repository.Commit("docs/guide.md", "changed");

        // Act
        var run = await repository.CheckTracked("--base", repository.Base);

        // Assert
        run.ExitCode.ShouldBe(1, run.Error);
        run.Error.ShouldContain("Git change inspection failed.", StringComparison.Ordinal);
        run.Output.ShouldContainInOrder(["FAIL: git (Git change inspection failed)", "docs-ran", "ran 1, skipped 0"]);
    }

    [Theory]
    [InlineData("\"*.props\"")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[\" \"]")]
    [InlineData("[1]")]
    [InlineData("[\"a\\u0000b\"]")]
    public async Task Invalid_changes_fail_before_running_a_lane(string changes)
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(DocsLane, $$"""{ "pathspec": "docs/*", "changes": {{changes}}, "command": ["git"] }""");

        // Act
        var run = await repository.CheckTracked();

        // Assert
        run.ExitCode.ShouldBe(1, run.Output);
        run.Error.ShouldContain("Lane 2 changes must be a nonempty array of Git pathspecs.", StringComparison.Ordinal);
        run.Output.ShouldNotContain("docs-ran", StringComparison.Ordinal);
    }
}
