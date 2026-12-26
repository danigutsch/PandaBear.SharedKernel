namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how a green candidate lands and what happens to its members.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class CandidatesTests
{
    [Fact]
    public async Task A_member_that_moved_since_the_candidate_was_built_stops_the_landing()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2);
        var candidates = new Candidates(scenario.Forge, scenario.Git, Rows.Policy, scenario.Lines.Add);
        var candidate = await candidates.Start([Rows.Row(1), Rows.Row(2) with { Sha = "older" }], allOrNothing: false, TestContext.Current.CancellationToken);

        // Act
        var landed = await candidates.Land(candidate.ShouldNotBeNull(), TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse("the checks judged the head that was merged in, and the member has another one now");
        scenario.Forge.CallsOf("merge").ShouldBeEmpty();
        scenario.Forge.CallsOf("close").ShouldBe(["close #100"]);
    }

    [Fact]
    public async Task A_member_branch_that_moved_after_the_landing_is_kept_and_reported()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2);
        var candidates = new Candidates(scenario.Forge, scenario.Git, Rows.Policy, scenario.Lines.Add);
        var candidate = await candidates.Start([Rows.Row(1), Rows.Row(2)], allOrNothing: false, TestContext.Current.CancellationToken);
        scenario.Forge.Branches["feat/2"] = new ForgeBranch("pushed-later", []);

        // Act
        var landed = await candidates.Land(candidate.ShouldNotBeNull(), TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeTrue();
        scenario.Forge.CallsOf("delete").ShouldBe(["delete feat/1"], "a branch that moved holds commits that are in no pull request and not in the trunk");
        candidates.Stranded.Keys.ToArray().ShouldBe([2L]);
    }
}
