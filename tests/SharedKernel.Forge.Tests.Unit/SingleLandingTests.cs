namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards the landing of one named pull request.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class SingleLandingTests
{
    [Fact]
    public async Task A_number_that_is_no_open_pull_request_is_not_merged()
    {
        // Arrange
        var scenario = new TrainScenario();

        // Act
        var landed = await scenario.Train().LandOne(9, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.ShouldBe(["#9 not merged: it is not an open pull request"]);
    }

    [Fact]
    public async Task A_pull_request_from_another_repository_is_not_merged_even_with_its_checks_ignored()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, fromFork: true);

        // Act
        var landed = await scenario.Train().LandOne(1, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldBe(["#1 not merged: " + QueueSurvey.RefusedFork]);
    }

    [Fact]
    public async Task A_conflict_is_never_overridden()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, mergeable: false);

        // Act
        var landed = await scenario.Train().LandOne(1, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.ShouldBe(["#1 not merged: " + QueuePlanner.ParkConflict]);
    }

    [Fact]
    public async Task A_pull_request_stacked_on_an_open_one_is_not_merged_into_that_branch()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2, @base: "feat/1");

        // Act
        var landed = await scenario.Train().LandOne(2, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Forge.Calls.ShouldBeEmpty("it would read merged while the trunk did not move");
        scenario.Lines.ShouldBe(["#2 not merged: it is stacked on feat/1, which has not landed; merging it would move its commits into that branch and not into main"]);
    }

    [Fact]
    public async Task Checks_that_have_not_succeeded_hold_a_pull_request_unless_they_are_ignored()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1, state: "pending");

        // Act
        var held = await scenario.Train().LandOne(1, ignoreChecks: false, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);
        var landed = await scenario.Train().LandOne(1, ignoreChecks: true, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        held.ShouldBeFalse();
        landed.ShouldBeTrue();
        scenario.Lines.ShouldBe(["#1 not merged: its checks are pending", "#1 feat/1 MERGED"]);
        scenario.Forge.Calls.ShouldBe(["merge #1 sha1 Merge"], "the merge names the head that was read");
    }

    [Fact]
    public async Task Without_force_a_landing_is_only_described()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);

        // Act
        var landed = await scenario.Train().LandOne(1, ignoreChecks: false, force: false, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeTrue();
        scenario.Forge.Calls.ShouldBeEmpty();
        scenario.Lines.ShouldBe(["would merge #1 feat/1 (success). Preview only; pass --force to merge."]);
    }

    [Fact]
    public async Task A_merge_that_the_forge_refuses_is_reported_with_its_reason()
    {
        // Arrange
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Fault = static call => call == "merge #1" ? new ForgeException("the head moved", 409) : null;

        // Act
        var landed = await scenario.Train().LandOne(1, ignoreChecks: false, force: true, scenario.Lines.Add, TestContext.Current.CancellationToken);

        // Assert
        landed.ShouldBeFalse();
        scenario.Lines.ShouldBe(["#1 not merged: the head moved"]);
    }
}
