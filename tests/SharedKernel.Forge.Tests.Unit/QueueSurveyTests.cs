namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how the open pull requests are read.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class QueueSurveyTests
{
    [Fact]
    public async Task A_check_that_the_base_requires_and_that_has_not_reported_keeps_the_pull_request_pending()
    {
        // Arrange
        var forge = new FakeForge();
        forge.Branches["main"] = new ForgeBranch("trunk", ["check", "policy"]);
        forge.Add(1);

        // Act
        var rows = await new QueueSurvey(forge, Rows.Policy).Read(new Dictionary<long, string>(), TestContext.Current.CancellationToken);

        // Assert
        rows.ShouldHaveSingleItem().Status.ShouldBe(CheckState.Pending, "the forge would refuse the merge although every check that reported is green");
    }

    [Fact]
    public async Task A_parked_head_is_listed_without_being_judged_until_it_moves()
    {
        // Arrange
        var forge = new FakeForge();
        forge.Add(1);

        // Act
        var parked = await new QueueSurvey(forge, Rows.Policy).Read(new Dictionary<long, string> { [1] = "sha1" }, TestContext.Current.CancellationToken);
        var moved = await new QueueSurvey(forge, Rows.Policy).Read(new Dictionary<long, string> { [1] = "older" }, TestContext.Current.CancellationToken);

        // Assert
        parked.ShouldHaveSingleItem().Parked.ShouldBeTrue();
        moved.ShouldHaveSingleItem().Status.ShouldBe(CheckState.Success);
    }

    [Fact]
    public async Task A_pull_request_whose_base_is_gone_cannot_merge()
    {
        // Arrange
        var forge = new FakeForge();
        forge.Add(1, @base: "gone");

        // Act
        var rows = await new QueueSurvey(forge, Rows.Policy).Read(new Dictionary<long, string>(), TestContext.Current.CancellationToken);

        // Assert
        rows.ShouldHaveSingleItem().Mergeable.ShouldBeFalse();
    }
}
