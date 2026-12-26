namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards which pull requests count as stacked and how a stack is read.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class StackRelationTests
{
    [Fact]
    public void A_pull_request_is_stacked_when_its_base_is_the_head_of_another_open_one()
    {
        // Act
        var stacked = StackRelation.Stacked([("a", "main"), ("b", "a"), ("c", "gone"), ("d", "d")]);

        // Assert
        stacked.ShouldHaveSingleItem().ShouldBe(new KeyValuePair<string, string>("b", "a"), "a base without an open pull request moves nothing, and a pull request onto itself would wait for itself");
    }

    [Fact]
    public void A_stack_is_read_bottom_first()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(3, head: "c", @base: "b"), Rows.Row(1, head: "a"), Rows.Row(2, head: "b", @base: "a"), Rows.Row(9)];

        // Act
        var (layers, problem) = StackRelation.Chain(rows, 3, "main");

        // Assert
        problem.ShouldBeNull();
        layers.Select(static layer => layer.Number).ShouldBe([1L, 2L, 3L]);
    }

    [Fact]
    public void A_chain_that_does_not_reach_the_trunk_is_no_stack()
    {
        // Arrange
        QueuedPullRequest[] rows = [Rows.Row(2, head: "b", @base: "release")];

        // Act
        var (layers, problem) = StackRelation.Chain(rows, 2, "main");

        // Assert
        layers.ShouldBeEmpty();
        problem.ShouldNotBeNull().ShouldContain("release", StringComparison.Ordinal);
    }

    [Fact]
    public void A_pull_request_that_is_not_open_is_no_stack()
    {
        // Act
        var (_, problem) = StackRelation.Chain([Rows.Row(1)], 5, "main");

        // Assert
        problem.ShouldBe("#5 is not an open pull request.");
    }
}
