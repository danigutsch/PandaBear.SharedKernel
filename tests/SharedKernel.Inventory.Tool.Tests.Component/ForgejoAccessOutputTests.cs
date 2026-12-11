namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact lines, order and refusals of the Owners-team convergence.</summary>
public sealed class ForgejoAccessOutputTests
{
    [Fact]
    public async Task Apply_prints_each_addition_then_the_separator_then_the_re_read_report()
    {
        using var f = new ForgejoFixture();

        var result = await f.Run("access", "apply");

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldStartWith("OK alice: added to acme/Owners\nOK bob: added to acme/Owners\n--- re-verify ---\n", StringComparison.Ordinal);
        result.Output.ShouldEndWith("OK: every declared person with an account is in acme/Owners\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task People_in_the_team_who_are_not_declared_are_listed_sorted_without_regard_to_case()
    {
        using var f = new ForgejoFixture();
        f.Forge.Owners = ["zed", "amy", "Mike", "alice", "bob"];

        var result = await f.Run("access", "plan");

        result.ExitCode.ShouldBe(0, result.Output);
        var notes = result.Output.Split('\n').Where(static line => line.Contains("in acme/Owners but not declared", StringComparison.Ordinal)).Select(static line => line.Split(':')[0]).ToArray();
        notes.ShouldBe(["NOTE amy", "NOTE Mike", "NOTE zed"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task A_team_without_a_positive_identifier_is_refused_before_any_member_is_read(long id)
    {
        using var f = new ForgejoFixture();
        f.Forge.TeamId = id;

        var result = await f.Run("access", "apply");

        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("did not confirm", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }
}
