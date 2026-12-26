namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the cascading rebase of a stack in a real clone.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class StackGitTests
{
    [Fact]
    public async Task Every_layer_is_rebased_onto_the_layer_below_and_all_move_together()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var lower = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var upper = await scenario.Branch(2, "feat/b", "feat/a", "b.txt", "b\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("trunk.txt", "moved\n", TestContext.Current.CancellationToken);
        var git = new StackGit(scenario.Git, Rows.Policy, verifySignatures: false);
        List<string> lines = [];

        // Act
        var restacked = await git.Restack([lower, upper], oldBase: null, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeTrue(string.Join('\n', lines));
        var subjects = await scenario.RemoteSubjects("main~1..feat/b", TestContext.Current.CancellationToken);
        subjects.ShouldBe(["feat: feat/b", "feat: feat/a", "feat: trunk moves"], "the upper layer holds only its own commit on top of the new lower layer");
        var lowerNow = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        var below = await scenario.Remote("feat/b~1", TestContext.Current.CancellationToken);
        below.ShouldBe(lowerNow);
    }

    [Fact]
    public async Task A_conflict_in_an_upper_layer_puts_every_branch_back_and_pushes_nothing()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var lower = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var upper = await scenario.Branch(2, "feat/b", "feat/a", "shared.txt", "b\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("shared.txt", "trunk\n", TestContext.Current.CancellationToken);
        var git = new StackGit(scenario.Git, Rows.Policy, verifySignatures: false);
        List<string> lines = [];

        // Act
        var restacked = await git.Restack([lower, upper], oldBase: null, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeFalse();
        var remoteLower = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        var localLower = await scenario.Local("feat/a", TestContext.Current.CancellationToken);
        var localUpper = await scenario.Local("feat/b", TestContext.Current.CancellationToken);
        remoteLower.ShouldBe(lower.Sha, "the forge never holds half a stack");
        localLower.ShouldBe(lower.Sha, "the lower layer rebased cleanly, and is put back because the stack did not");
        localUpper.ShouldBe(upper.Sha);
    }

    [Fact]
    public async Task A_local_branch_that_differs_from_the_forge_is_not_rebased()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var lower = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var git = new StackGit(scenario.Git, Rows.Policy, verifySignatures: false);
        List<string> lines = [];

        // Act
        var restacked = await git.Restack([lower with { Sha = await scenario.Local("main", TestContext.Current.CancellationToken) }], oldBase: null, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeFalse("a rebase that started from another commit than the forge has would drop or revive commits");
        var remote = await scenario.Remote("feat/a", TestContext.Current.CancellationToken);
        remote.ShouldBe(lower.Sha);
    }

    [Fact]
    public async Task The_rest_of_a_stack_moves_onto_the_trunk_after_its_parent_landed_as_a_squash()
    {
        // Arrange
        using var scenario = await ForgeClone.Create(TestContext.Current.CancellationToken);
        var landed = await scenario.Branch(1, "feat/a", "main", "a.txt", "a\n", TestContext.Current.CancellationToken);
        var rest = await scenario.Branch(2, "feat/b", "feat/a", "b.txt", "b\n", TestContext.Current.CancellationToken);
        await scenario.AdvanceTrunk("a.txt", "a\n", TestContext.Current.CancellationToken);
        var git = new StackGit(scenario.Git, Rows.Policy, verifySignatures: false);
        List<string> lines = [];

        // Act
        var restacked = await git.Restack([rest with { Base = "main" }], oldBase: landed.Sha, lines.Add, TestContext.Current.CancellationToken);

        // Assert
        restacked.ShouldBeTrue(string.Join('\n', lines));
        var subjects = await scenario.RemoteSubjects("main..feat/b", TestContext.Current.CancellationToken);
        subjects.ShouldBe(["feat: feat/b"], "the commits of the parent are in the trunk as one other commit, so only what is above the old tip of the parent is replayed");
    }
}
