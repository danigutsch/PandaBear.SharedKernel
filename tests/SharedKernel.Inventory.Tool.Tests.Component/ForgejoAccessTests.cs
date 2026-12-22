using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that declared admins converge into the Owners team, without errors for first logins and without removals.</summary>
public sealed class ForgejoAccessTests
{
    [Fact]
    public async Task Plan_reports_missing_pending_and_undeclared_people_and_writes_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("access", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("DRIFT alice: not in acme/Owners (would add)", StringComparison.Ordinal);
        result.Output.ShouldContain("DRIFT bob: not in acme/Owners (would add)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE carol: pending first login (no Forgejo account yet)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE dave: in acme/Owners but not declared (left alone", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Verify_exits_nonzero_on_drift_and_zero_when_only_a_first_login_is_pending()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var verifyRun = await f.Run("access", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(1);
        f.Forge.Owners = ["ALICE", "bob", "dave"];
        var result = await f.Run("access", "verify");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK: every declared person with an account is in acme/Owners", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_adds_only_the_missing_accounts_and_never_removes_an_undeclared_owner()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("access", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.Writes.Select(static w => (w.Method, w.Path)).ShouldBe([("PUT", "/api/v1/teams/7/members/alice"), ("PUT", "/api/v1/teams/7/members/bob")]);
        f.Forge.Owners.ShouldBe(["dave", "alice", "bob"]);
        result.Output.ShouldContain("NOTE carol: pending first login", StringComparison.Ordinal);
        var planRun = await f.Run("access", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.Output.ShouldNotContain("DRIFT", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_login_between_runs_is_picked_up_by_the_next_apply()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var applyRun = await f.Run("access", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Forge.Accounts.Add("carol");
        var verifyRun = await f.Run("access", "verify");
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ExitCode.ShouldBe(1);
        var secondApplyRun = await f.Run("access", "apply");
        secondApplyRun.ShouldNotLeakSecrets();
        secondApplyRun.ExitCode.ShouldBe(0);
        f.Forge.Owners.ShouldContain("carol");
    }

    [Fact]
    public async Task A_team_name_is_matched_without_regard_to_case_and_a_missing_team_is_an_error()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.TeamName = "owners";

        // Act, Assert
        var planRun = await f.Run("access", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ExitCode.ShouldBe(0);
        f.Forge.TeamName = "Maintainers";
        var applyRun = await f.Run("access", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(2);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_write_leaves_the_rest_for_a_retry()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Fail("PUT", "members/bob", HttpStatusCode.Forbidden);

        // Act
        var first = await f.Run("access", "apply");

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(2);
        first.Output.ShouldContain("HTTP 403", StringComparison.Ordinal);
        f.Forge.Owners.ShouldBe(["dave", "alice"]);
        var applyRun = await f.Run("access", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(0);
        f.Forge.Owners.ShouldBe(["dave", "alice", "bob"]);
    }

    [Fact]
    public async Task An_acknowledged_write_that_does_not_take_effect_fails_the_read_back()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.IgnoreWrites = true;

        // Act, Assert
        var applyRun = await f.Run("access", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_wrong_token_changes_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("access", "apply", token: "wrong-token");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("HTTP 401", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Lists_longer_than_one_page_are_read_completely()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Accounts = [.. Enumerable.Range(0, 120).Select(static n => $"user{n}"), "alice", "bob", "carol"];

        // Act
        var result = await f.Run("access", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("pending first login", StringComparison.Ordinal);
        f.Forge.Requests.Count(static r => r.Path.Contains("admin/users", StringComparison.Ordinal)).ShouldBeGreaterThan(2);
    }
}
