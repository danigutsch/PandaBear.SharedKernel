using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an unusable Forgejo answer ends the command without a write and without disclosing the answer.</summary>
public sealed class ForgejoMalformedResponseTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("not json")]
    [InlineData("[{\"username\":\"acme\"}")]
    public async Task A_listing_in_the_wrong_shape_stops_both_commands(string body)
    {
        using var f = new ForgejoFixture();
        f.Forge.Override = body;
        foreach (var group in new[] { "protection", "access" })
        {
            var result = await f.Run(group, "apply");
            result.ExitCode.ShouldBe(1);
            result.Output.ShouldNotContain("not json", StringComparison.Ordinal);
        }

        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_redirect_or_refusal_is_not_followed_or_trusted(HttpStatusCode status)
    {
        using var f = new ForgejoFixture();
        f.Forge.OverrideStatus = status;
        (await f.Run("protection", "verify")).ExitCode.ShouldBe(1);
        f.Forge.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_response_over_the_limit_is_refused()
    {
        using var f = new ForgejoFixture();
        f.Forge.Override = "[" + new string(' ', 1_100_000) + "]";
        (await f.Run("access", "plan")).ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_team_without_a_usable_identifier_or_a_member_without_a_login_is_refused()
    {
        using var f = new ForgejoFixture();
        f.Forge.Override = """[{"name":"Owners","id":0}]""";
        (await f.Run("access", "plan")).ExitCode.ShouldBe(1);
        f.Forge.Override = """[{"name":"Owners","id":7,"login":null}]""";
        (await f.Run("access", "plan")).ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_repository_listing_without_a_full_name_or_default_branch_type_is_refused()
    {
        using var f = new ForgejoFixture();
        f.Forge.Override = """[{"username":"acme","name":"acme","full_name":null}]""";
        (await f.Run("protection", "plan")).ExitCode.ShouldBe(1);
    }
}
