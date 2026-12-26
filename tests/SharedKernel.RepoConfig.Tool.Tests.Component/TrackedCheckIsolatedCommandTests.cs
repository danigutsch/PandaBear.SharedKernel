namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises <c>check-tracked --isolated</c>, which checks the commit in a scratch checkout with a reduced environment.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class TrackedCheckIsolatedCommandTests
{
    private const string TokenName = "FORGEJO_TOKEN";

    [Fact]
    public async Task The_lanes_read_the_commit_and_not_the_work_tree()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(TrackedCheckScenario.ShellLane("pwd; cat src/app.txt; echo; ls src"));
        repository.WriteUncommitted("src/app.txt", "edited");
        repository.WriteUncommitted("src/untracked.txt", "new");

        // Act
        var run = await repository.CheckTracked("--isolated", "--strict");
        var workTreeFile = await repository.ReadWorkTree("src/app.txt");

        // Assert
        run.ShouldSucceed("The commit is clean; the work tree edits are not part of it.");
        run.Output.ShouldContain("app\napp.txt\n", StringComparison.Ordinal);
        run.Output.ShouldNotContain("edited", StringComparison.Ordinal);
        run.Output.ShouldNotContain("untracked.txt", StringComparison.Ordinal);
        run.Output.ShouldNotContain(repository.Root, StringComparison.Ordinal);
        workTreeFile.ShouldBe("edited");
    }

    [Fact]
    public async Task The_lanes_receive_no_token_of_the_caller()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(TrackedCheckScenario.ShellLane($"echo token=${TokenName}. path=${{PATH:+set}}"));
        repository.SetEnvironment(TokenName, "fixture-token");

        // Act
        var isolated = await repository.CheckTracked("--isolated");
        var direct = await repository.CheckTracked();

        // Assert
        isolated.ShouldSucceed("The lane runs without the token.");
        isolated.Output.ShouldContain("token=. path=set", StringComparison.Ordinal);
        direct.Output.ShouldContain("token=fixture-token.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_lanes_keep_the_job_marker_and_cannot_prompt_for_a_credential()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(
            TrackedCheckScenario.ShellLane("echo ci=$CI. telemetry=$DOTNET_CLI_TELEMETRY_OPTOUT. prompt=$GIT_TERMINAL_PROMPT."));
        repository.SetEnvironment("CI", "true");
        repository.SetEnvironment("DOTNET_CLI_TELEMETRY_OPTOUT", "1");
        repository.SetEnvironment("GIT_TERMINAL_PROMPT", "1");

        // Act
        var run = await repository.CheckTracked("--isolated");

        // Assert
        run.ShouldSucceed("The lane runs with the marker of the job.");
        run.Output.ShouldContain("ci=true. telemetry=1. prompt=0.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_selects_the_lanes_of_the_scratch_checkout()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(
            TrackedCheckScenario.Lane("build", "src/*"), TrackedCheckScenario.Lane("docs", "docs/*"));
        await repository.Commit("docs/guide.md", "changed");

        // Act
        var run = await repository.CheckTracked("--isolated", "--base", repository.Base);

        // Assert
        run.ShouldSucceed("The base is fetched into the scratch checkout and compared there.");
        run.Output.ShouldContainInOrder(["skip: git (no changed files)", "docs-ran", "ran 1, skipped 1 in "]);
    }

    [Fact]
    public async Task A_base_that_the_checkout_does_not_hold_runs_every_lane()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(
            TrackedCheckScenario.Lane("build", "src/*"), TrackedCheckScenario.Lane("docs", "docs/*"));

        // Act
        var run = await repository.CheckTracked("--isolated", "--base", new string('a', 40));

        // Assert
        run.ShouldSucceed("An unknown base is reported and selects nothing.");
        run.Output.ShouldContainInOrder(["run every lane: ", "build-ran", "docs-ran", "ran 2, skipped 0 in "]);
    }

    [Fact]
    public async Task A_lane_that_leaves_the_scratch_checkout_dirty_does_not_touch_the_work_tree()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes(TrackedCheckScenario.ShellLane("echo generated > src/generated.txt"));

        // Act
        var run = await repository.CheckTracked("--isolated");
        var generated = await repository.ReadWorkTree("src/generated.txt");

        // Assert
        run.ShouldSucceed("The lane wrote into the scratch checkout, which is deleted.");
        generated.ShouldBeNull();
    }

    [Fact]
    public async Task A_commit_that_holds_its_baseline_files_passes()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithBaseline(TrackedCheckScenario.Lane("build", "src/*"));

        // Act
        var run = await repository.CheckTracked("--isolated");

        // Assert
        run.ShouldSucceed("Applying the baseline to the commit changes nothing.");
        run.Output.ShouldContainInOrder(["build-ran", "ran 1, skipped 0 in "]);
    }

    [Theory]
    [InlineData(false, "the baseline creates a file that the commit does not hold")]
    [InlineData(true, "the baseline cannot be applied to the commit")]
    public async Task A_commit_that_differs_from_its_baseline_fails_before_a_lane_runs(bool edited, string expected)
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithBaseline(TrackedCheckScenario.Lane("build", "src/*"));
        await repository.CommitBaselineDrift(".gitattributes", edited);

        // Act
        var run = await repository.CheckTracked("--isolated");

        // Assert
        run.ExitCode.ShouldBe(1, run.Error);
        run.Output.ShouldContain($"FAIL: {expected}", StringComparison.Ordinal);
        run.Output.ShouldNotContain("build-ran", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lane_program_named_by_path_is_the_file_of_the_commit()
    {
        // Arrange
        using var repository = await TrackedCheckScenario.WithLanes("""{ "name": "program", "pathspec": "src/*", "command": ["tools/lane.sh"] }""");
        await repository.CommitProgram("tools/lane.sh", "echo committed-program");
        repository.WriteUncommitted("tools/lane.sh", "#!/bin/sh\necho edited-program\n");

        // Act
        var run = await repository.CheckTracked("--isolated");

        // Assert
        run.ShouldSucceed("The path resolves in the scratch checkout.");
        run.Output.ShouldContain("committed-program", StringComparison.Ordinal);
        run.Output.ShouldNotContain("edited-program", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_directory_outside_a_work_tree_fails_before_a_checkout_is_made()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        var initialize = await HookProfileTestOperations.RunGit(workspace, ["init", "--bare", "--template="]);

        // Act
        var result = await NewTestOperations.CheckTracked(workspace, "--isolated");

        // Assert
        initialize.ExitCode.ShouldBe(0, initialize.Error);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL: checks require a Git work tree", StringComparison.Ordinal);
    }
}
