using System.Runtime.Versioning;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the Git work of the train in a real clone: the candidate branch and the re-sync of a behind branch.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TrainGitTests
{
    [Fact]
    public async Task A_candidate_is_the_trunk_plus_one_merge_commit_per_member()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var first = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var second = await scenario.Branch(2, "feat/b", "main", "b.txt", "b\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var build = await git.BuildCandidate("train/candidate-1-2", [first, second], allOrNothing: false, TestContext.Current.CancellationToken);

        // Assert
        var pushed = await scenario.Remote("train/candidate-1-2", TestContext.Current.CancellationToken);
        pushed.ShouldBe(build.Sha);
        var merges = await scenario.RemoteSubjects("main..train/candidate-1-2", TestContext.Current.CancellationToken, firstParent: true);
        var all = await scenario.RemoteSubjects("main..train/candidate-1-2", TestContext.Current.CancellationToken);
        merges.ShouldBe(["train: #2 feat: change 2", "train: #1 feat: change 1"], "the candidate starts on the tip of the trunk and adds nothing but the merges");
        all.Order(StringComparer.Ordinal).ToArray().ShouldBe(
            ["feat: feat/a", "feat: feat/b", "train: #1 feat: change 1", "train: #2 feat: change 2"],
            "the head of each member stays an ancestor of what lands, which is how the forge sees it as landed");
        build.Kept.ShouldBe([first, second]);
    }

    [Fact]
    public async Task A_member_that_conflicts_is_evicted_from_a_batch_and_fails_a_stack()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var first = await scenario.Branch(1, "feat/a", "main", "same.txt", "a\n", TestContext.Current.CancellationToken);
        var second = await scenario.Branch(2, "feat/b", "main", "same.txt", "b\n", TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var build = await git.BuildCandidate("train/candidate-1-2", [first, second], allOrNothing: false, TestContext.Current.CancellationToken);
        var exception = await ShouldAssertionExtensions.ShouldThrow<GitCommandException>(
            async () => await git.BuildCandidate("train/candidate-stack", [first, second], allOrNothing: true, TestContext.Current.CancellationToken));

        // Assert
        build.Kept.ShouldBe([first]);
        build.Evicted.ShouldBe([second]);
        exception.Message.ShouldStartWith("#2 feat/b does not merge into the candidate", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_candidate_with_an_unsigned_commit_is_not_pushed()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var first = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<GitCommandException>(
            async () => await git.BuildCandidate("train/candidate-1", [first], allOrNothing: true, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain("not signed", StringComparison.Ordinal);
        var branches = await scenario.Clone.RunGit(["ls-remote", "--heads", "origin", "train/*"], TestContext.Current.CancellationToken);
        branches.ShouldBeEmpty("a trunk that requires signed commits would refuse the candidate after its round was paid for");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task No_hook_of_the_clone_runs_while_a_candidate_is_built()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var first = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var marker = Path.Combine(scenario.Clone.RootPath, "hook-ran");
        foreach (var hook in (string[])["post-checkout", "post-merge", "pre-merge-commit", "commit-msg", "pre-push"])
        {
            var path = Path.Combine(scenario.Clone.RootPath, "hooks", hook);
            scenario.Clone.WriteText(Path.Combine("hooks", hook), $"#!/bin/sh\ntouch '{marker}'\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await scenario.Clone.RunGit(["config", "core.hooksPath", Path.Combine(scenario.Clone.RootPath, "hooks")], TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        await git.BuildCandidate("train/candidate-1", [first], allOrNothing: true, TestContext.Current.CancellationToken);

        // Assert
        marker.ShouldNotExistAsFile("a hooks directory can be tracked, and the candidate worktree holds the commits of pull requests, so a hook would run code that a pull request brought");
    }

    [Fact]
    public async Task A_behind_branch_is_rebased_onto_its_base_and_pushed()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["checkout", "--quiet", "feat/a"], TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var outcome = await git.Sync(row, TestContext.Current.CancellationToken);

        // Assert
        outcome.ShouldBe(new SyncOutcome(null, null, await scenario.Remote("feat/a", TestContext.Current.CancellationToken)));
        var subjects = await scenario.RemoteSubjects("main~1..feat/a", TestContext.Current.CancellationToken);
        subjects.ShouldBe(["feat: feat/a", "feat: trunk moves"]);
    }

    [Fact]
    public async Task A_branch_that_the_forge_moved_meanwhile_is_not_overwritten()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["push", "--quiet", "--force", "origin", "main:refs/heads/feat/a"], TestContext.Current.CancellationToken);
        var moved = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["checkout", "--quiet", "feat/a"], TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var outcome = await git.Sync(row, TestContext.Current.CancellationToken);

        // Assert
        outcome.Failure.ShouldNotBeNull("the push names the head that was judged, and the forge has another one");
        var remote = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        remote.ShouldBe(moved);
    }

    [Fact]
    public async Task A_branch_that_no_worktree_holds_is_parked_and_not_rebased()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var outcome = await git.Sync(row, TestContext.Current.CancellationToken);

        // Assert
        outcome.Park.ShouldBe("no worktree of this clone holds the branch");
    }

    [Fact]
    public void A_pull_request_without_a_branch_is_updated_under_the_topic_that_the_forge_names()
    {
        // Act
        var push = TrainGit.BranchlessPush("origin", "main", "change");

        // Assert
        push.ShouldBe(
            ["push", "--quiet", "origin", "HEAD:refs/for/main", "-o", "topic=change", "-o", "force-push=true"],
            "the forge matches the pull request by topic, so another topic opens a second pull request with the same change");
    }

    [Fact]
    public async Task A_pull_request_without_a_branch_is_not_pushed_when_its_topic_is_unknown()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await scenario.Branch(1, "local-name", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["checkout", "--quiet", "local-name"], TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var outcome = await git.Sync(row with { Head = "refs/pull/1/head" }, TestContext.Current.CancellationToken);

        // Assert
        outcome.Park.ShouldBe("the forge does not tell the topic of this pull request, so a push could not update it", userMessage: "the name of the local branch is not the topic");
        var pushed = await scenario.Clone.RunGit(["ls-remote", "origin", "refs/for/*"], TestContext.Current.CancellationToken);
        pushed.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_local_branch_that_is_not_at_the_head_of_the_forge_is_not_rebased_or_pushed()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        await scenario.Clone.RunGit(["checkout", "--quiet", "feat/a"], TestContext.Current.CancellationToken);
        await scenario.Clone.Commit("local.txt", "not pushed\n", "feat: local work", TestContext.Current.CancellationToken);
        var git = new TrainGit(scenario.Git, Rows.Policy, verifySignatures: false);

        // Act
        var outcome = await git.Sync(row, TestContext.Current.CancellationToken);

        // Assert
        outcome.Park.ShouldNotBeNull("the push would publish commits that their author has not pushed").ShouldEndWith("push or fetch first, so the rebase starts from what the forge has", StringComparison.Ordinal);
        var remote = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        remote.ShouldBe(row.Sha);
    }
}
