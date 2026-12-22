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
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        f.Forge.Override = body;

        // Assert
        foreach (var group in new[] { "protection", "access" })
        {
            var result = await f.Run(group, "apply");
            result.ShouldNotLeakSecrets();
            result.ExitCode.ShouldBe(2);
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
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.OverrideStatus = status;

        // Act, Assert
        var verifyRun = await f.Run("protection", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(2);
        f.Forge.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_response_over_the_limit_is_refused()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Override = "[" + new string(' ', 1_100_000) + "]";

        // Act, Assert
        var planRun = await f.Run("access", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_team_without_a_usable_identifier_or_a_member_without_a_login_is_refused()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Override = """[{"name":"Owners","id":0}]""";

        // Act, Assert
        var planRun = await f.Run("access", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
        f.Forge.Override = """[{"name":"Owners","id":7,"login":null}]""";
        var secondPlanRun = await f.Run("access", "plan");
        secondPlanRun.ShouldNotLeakSecrets();
        secondPlanRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_repository_listing_without_a_full_name_or_default_branch_type_is_refused()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Override = """[{"username":"acme","name":"acme","full_name":null}]""";

        // Act, Assert
        var planRun = await f.Run("protection", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(2);
    }
}
