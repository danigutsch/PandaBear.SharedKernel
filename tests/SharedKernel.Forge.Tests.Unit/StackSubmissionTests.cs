using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the opening of the pull requests of a stack and the previews of the stack commands.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class StackSubmissionTests
{
    [Fact]
    public async Task Without_force_a_submission_only_says_what_it_would_open()
    {
        // Arrange
        using var clone = await ForgeClone.Create(TestContext.Current.CancellationToken);
        await clone.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await clone.Branch(2, "feat/b", "feat/a", "b.txt", "b\n", TestContext.Current.CancellationToken);
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, head: "feat/a", @base: "release");

        // Act
        var submitted = await scenario.Stack(new StackGit(clone.Git, Rows.Policy, verifySignatures: false)).Submit(["feat/a", "feat/b"], force: false, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        submitted.ShouldBeTrue();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldBe(
        [
            "feat/a: #1 is open onto release, but the stack expects main; change its base on the forge",
            "would open a pull request for feat/b onto feat/a: feat: feat/b",
            "Preview only; nothing was pushed or opened. Pass --force to submit.",
        ]);
    }

    [Fact]
    public async Task A_submission_pushes_the_branches_and_opens_only_the_missing_pull_requests()
    {
        // Arrange
        using var clone = await ForgeClone.Create(TestContext.Current.CancellationToken);
        await clone.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        await clone.Clone.RunGit(["checkout", "--quiet", "-B", "feat/b", "feat/a"], TestContext.Current.CancellationToken);
        await clone.Clone.Commit("b.txt", "b\n", "feat: second layer", TestContext.Current.CancellationToken);
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, head: "feat/a");

        // Act
        await scenario.Stack(new StackGit(clone.Git, Rows.Policy, verifySignatures: false)).Submit(["feat/a", "feat/b"], force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        scenario.Forge.Calls.ShouldBe(["open feat/b onto feat/a"]);
        scenario.Lines.ShouldBe(["feat/a: #1 is open onto main", "opening a pull request for feat/b onto feat/a: feat: second layer", "feat/b: opened #100 onto feat/a"]);
        var pushed = await clone.Remote("feat/b", TestContext.Current.CancellationToken);
        pushed.ShouldBe(await clone.Local("feat/b", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("feat/a feat/a")]
    [InlineData("feat/a main")]
    public async Task A_stack_names_each_branch_once_and_never_the_trunk(string branches)
    {
        // Arrange
        var scenario = new TrainScenario();
        var stack = scenario.Stack(new StackGit(new GitClone(Path.GetTempPath(), PathExecutableResolver.Default, static _ => null), Rows.Policy));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>(
            async () => await stack.Submit(branches.Split(' ', StringSplitOptions.RemoveEmptyEntries), force: true, scenario.Lines.Add, TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("branches");
        scenario.Forge.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_clone_nothing_is_submitted_or_restacked()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);

        // Act
        var submit = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(
            async () => await scenario.Stack().Submit(["feat/1"], force: true, scenario.Lines.Add, TestContext.Current.CancellationToken));
        var restack = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(
            async () => await scenario.Stack().Restack(1, oldBase: null, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken));

        // Assert
        submit.Message.ShouldBe("The stack has no clone to push from.");
        restack.Message.ShouldBe("The stack has no clone to rebase in.");
    }

    [Fact]
    public async Task Without_force_a_restack_only_names_the_rebases()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2, @base: "feat/1");
        var stack = scenario.Stack(new StackGit(new GitClone(Path.GetTempPath(), PathExecutableResolver.Default, static _ => null), Rows.Policy));

        // Act
        var previewed = await stack.Restack(2, oldBase: null, force: false, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        previewed.ShouldBeTrue();
        scenario.Lines.ShouldBe(["would rebase #1 feat/1 onto origin/main", "would rebase #2 feat/2 onto feat/1", "Preview only; nothing was rebased or pushed. Pass --force to restack."]);
    }

    [Fact]
    public async Task A_pull_request_without_a_branch_is_not_restacked()
    {
        // Arrange
        var scenario = new TrainScenario { Policy = Rows.Policy with { AcceptBranchless = true } };
        scenario.Forge.Add(3, head: "refs/pull/3/head", topic: "change");
        var stack = scenario.Stack(new StackGit(new GitClone(Path.GetTempPath(), PathExecutableResolver.Default, static _ => null), scenario.Policy));

        // Act
        var restacked = await stack.Restack(3, oldBase: null, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeFalse();
        scenario.Lines.ShouldBe(["#3 has no branch on the forge, so nothing can be stacked on it or restacked."]);
    }

    [Fact]
    public async Task A_restack_of_a_level_stack_moves_nothing_and_still_pushes_under_its_leases()
    {
        // Arrange
        using var clone = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var row = await clone.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, head: "feat/a");
        scenario.Forge.Rehead(1, row.Sha);

        // Act
        var restacked = await scenario.Stack(new StackGit(clone.Git, Rows.Policy, verifySignatures: false)).Restack(1, oldBase: null, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeTrue();
        scenario.Lines.ShouldBe(["#1 feat/a: already up to date", "pushed 1 branch(es) in one atomic push"]);
    }

    [Fact]
    public async Task A_stack_on_a_clone_is_read_from_the_forge()
    {
        // Arrange
        var forge = new FakeForge();
        forge.Add(1);
        var stack = new StackedPullRequests(forge, Path.GetTempPath(), Rows.Policy);

        // Act
        var lines = await stack.View(1, TestContext.Current.CancellationToken);

        // Assert
        lines.ShouldBe(["1. #1 feat/1 -> main: success, 0 behind, mergeable feat: change 1"]);
    }
}
