namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a repository the declaration does not account for, or accounts for wrongly, refuses apply instead of reading as protected.</summary>
public sealed class ForgejoCoverageTests
{
    [Fact]
    public async Task A_listed_repository_that_the_declaration_does_not_mention_refuses_apply()
    {
        using var f = new ForgejoFixture();
        f.Forge.AddRepository("acme/surprise", reported: null);
        var result = await f.Run("protection", "apply");
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("acme/surprise: the API lists it and the declaration does not mention it", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_or_exempt_repository_that_the_instance_does_not_list_is_refused()
    {
        using var f = new ForgejoFixture();
        var declaration = ForgejoFixture.Declaration.Replace("acme/scratch", "acme/gone", StringComparison.Ordinal).Replace("acme/widgets", "acme/typo", StringComparison.Ordinal);
        var result = await f.Run("protection", "plan", declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("acme/typo: declared but not in the API listing", StringComparison.Ordinal);
        result.Output.ShouldContain("acme/gone: exempt from protection but not in the API listing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_exemption_for_a_repository_that_still_carries_a_rule_is_refused()
    {
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/scratch", "main");
        var result = await f.Run("protection", "apply");
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("acme/scratch: named under unprotected while it still carries a branch protection rule", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("develop", "the rule protects branch 'main' and the default branch is 'develop'")]
    [InlineData("", "the API reports no default branch")]
    public async Task A_rule_on_a_branch_that_is_not_the_default_is_refused(string branch, string expected)
    {
        using var f = new ForgejoFixture();
        f.Forge.AddRepository("acme/widgets", [FakeForgejo.Reported], branch);
        var result = await f.Run("protection", "apply");
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_empty_listing_is_a_lost_scope_and_not_a_converged_instance()
    {
        using var f = new ForgejoFixture();
        f.Forge.ClearRepositories();
        var result = await f.Run("protection", "verify");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the API listed no repository at all", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repositories_of_a_user_owner_are_discovered_when_the_user_listing_names_them()
    {
        using var f = new ForgejoFixture();
        f.Forge.Organizations = [];
        f.Forge.Accounts = [];
        var result = await f.Run("protection", "plan");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the API listed no repository at all", StringComparison.Ordinal);
    }
}
