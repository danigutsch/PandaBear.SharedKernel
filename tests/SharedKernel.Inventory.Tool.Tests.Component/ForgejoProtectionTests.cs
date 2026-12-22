using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the read-only modes, the converging write path and the read-back requirement of branch protection.</summary>
public sealed class ForgejoProtectionTests
{
    [Fact]
    public async Task Plan_reports_what_apply_would_create_and_writes_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("DRIFT acme/widgets: no rule for branch 'main' (would create)", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
        f.Forge.Requests.All(request => request.Authorization == "token " + FakeForgejo.Token).ShouldBeTrue();
    }

    [Fact]
    public async Task Verify_fails_on_drift_and_passes_once_converged()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var drifted = await f.Run("protection", "verify");
        drifted.ShouldNotLeakSecrets();
        drifted.ExitCode.ShouldBe(1);
        f.Forge.AddRule("acme/widgets", "main");
        var converged = await f.Run("protection", "verify");
        converged.ShouldNotLeakSecrets();
        converged.ExitCode.ShouldBe(0, converged.Output);
        converged.Output.ShouldContain("OK acme/widgets", StringComparison.Ordinal);
        converged.Output.ShouldContain("No changes.", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_creates_the_rule_reads_it_back_and_leaves_a_second_plan_empty()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var rule = f.Forge.Rules("acme/widgets").ShouldHaveSingleItem();
        rule["required_approvals"]!.GetValue<int>().ShouldBe(1);
        rule["apply_to_admins"]!.GetValue<bool>().ShouldBeTrue();
        rule["status_check_contexts"]!.AsArray().Select(static c => c!.GetValue<string>()).ShouldBe([FakeForgejo.Reported]);
        f.Forge.Writes.ShouldHaveSingleItem().Path.ShouldBe("/api/v1/repos/acme/widgets/branch_protections");
        var planned = await f.Run("protection", "plan");
        planned.ShouldNotLeakSecrets();
        planned.Output.ShouldContain("No changes.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_patches_only_the_drifted_rule_and_names_only_the_changed_field()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main", approvals: 0);

        // Act
        var plan = await f.Run("protection", "plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.Output.ShouldContain("required_approvals expected 1, live 0", StringComparison.Ordinal);
        plan.Output.ShouldNotContain("enable_push", StringComparison.Ordinal);
        var applied = await f.Run("protection", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        var write = f.Forge.Writes.ShouldHaveSingleItem();
        write.Method.ShouldBe("PATCH");
        write.Path.ShouldBe("/api/v1/repos/acme/widgets/branch_protections/main");
        f.Forge.Rules("acme/widgets").ShouldHaveSingleItem()["required_approvals"]!.GetValue<int>().ShouldBe(1);
    }

    [Fact]
    public async Task The_repository_setting_is_converged_with_its_own_patch()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main");

        // Act
        var declaration = ForgejoFixture.Declaration.Replace("requiredApprovals: 1", "requiredApprovals: 1\n      deleteBranchAfterMerge: true", StringComparison.Ordinal);
        var planned = await f.Run("protection", "plan", declaration);

        // Assert
        planned.ShouldNotLeakSecrets();
        planned.Output.ShouldContain("repository setting differs: delete_branch_after_merge expected true, live false", StringComparison.Ordinal);
        var applied = await f.Run("protection", "apply", declaration);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Forge.Writes.ShouldHaveSingleItem().Path.ShouldBe("/api/v1/repos/acme/widgets");
        f.Forge.Repository("acme/widgets")["default_delete_branch_after_merge"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task Undeclared_rules_are_reported_and_survive_apply()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "release/*", approvals: 2);

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("NOTE acme/widgets: rule 'release/*' for branch 'release/*' is not declared", StringComparison.Ordinal);
        f.Forge.Rules("acme/widgets").Select(static r => r["rule_name"]!.GetValue<string>()).ShouldBe(["release/*", "main"]);
        f.Forge.Writes.ShouldNotContain(write => write.Method == "DELETE");
    }

    [Fact]
    public async Task A_context_that_was_never_reported_is_refused_with_no_change()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var declaration = ForgejoFixture.Declaration.Replace("ci / build (pull_request)", "ci / test (pull_request)", StringComparison.Ordinal);

        // Act
        var result = await f.Run("protection", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("were never reported", StringComparison.Ordinal);
        result.Output.ShouldContain("seen instead: ['ci / build (pull_request)']", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
        var planned = await f.Run("protection", "plan", declaration);
        planned.ShouldNotLeakSecrets();
        planned.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_repository_that_never_had_a_pull_request_cannot_have_a_context_required()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRepository("acme/widgets", reported: null);

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no pull request has ever run", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rule_without_a_status_context_does_not_read_pull_requests()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRepository("acme/widgets", reported: null);

        // Act
        var declaration = ForgejoFixture.Declaration.Replace("      statusChecks:\n        - \"ci / build (pull_request)\"\n", string.Empty, StringComparison.Ordinal);
        var applied = await f.Run("protection", "apply", declaration);

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Forge.Requests.ShouldNotContain(request => request.Path.Contains("/pulls", StringComparison.Ordinal));
        f.Forge.Rules("acme/widgets").ShouldHaveSingleItem()["enable_status_check"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task An_acknowledged_write_that_does_not_take_effect_fails_the_read_back()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.IgnoreWrites = true;

        // Act
        var result = await f.Run("protection", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("The read-back did not match the declaration.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_apply_changes_nothing_further_and_a_retry_converges()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Fail("POST", "branch_protections", HttpStatusCode.InternalServerError);

        // Act
        var first = await f.Run("protection", "apply");

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(2);
        first.Output.ShouldContain("HTTP 500", StringComparison.Ordinal);
        f.Forge.Rules("acme/widgets").ShouldBeEmpty();
        var applied = await f.Run("protection", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Forge.Rules("acme/widgets").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_wrong_token_fails_without_changing_state_and_the_right_one_succeeds()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var refused = await f.Run("protection", "apply", token: "wrong-token");

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain("HTTP 401", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
        var applied = await f.Run("protection", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_live_rule_with_a_null_field_or_unsorted_contexts_is_compared_without_failing()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddRule("acme/widgets", "main", contexts: [FakeForgejo.Reported]);
        f.Forge.Rules("acme/widgets")[0]["require_signed_commits"] = null;

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("require_signed_commits expected false, live absent", StringComparison.Ordinal);
        JsonNode.DeepEquals(f.Forge.Rules("acme/widgets")[0]["status_check_contexts"], new JsonArray(FakeForgejo.Reported)).ShouldBeTrue();
    }
}
