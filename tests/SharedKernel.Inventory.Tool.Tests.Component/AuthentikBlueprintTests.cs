using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that apply re-applies each declared instance, reads each back, and fails unless every one ended successful.</summary>
public sealed class AuthentikBlueprintTests
{
    [Fact]
    public async Task Apply_posts_to_each_declared_instance_reads_it_back_and_leaves_the_rest_alone()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddBlueprint("custom/undeclared.yaml");

        // Act
        var result = await f.Run("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Applied.ShouldBe(["custom/groups.yaml", "custom/apps.yaml"]);
        result.Output.ShouldContain("OK custom/groups.yaml: successful", StringComparison.Ordinal);
        result.Output.ShouldContain("OK custom/apps.yaml: successful", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE custom/undeclared.yaml: instance is not declared (left alone)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("system/", StringComparison.Ordinal);
        result.Output.ShouldContain("OK 2 blueprint(s) re-applied", StringComparison.Ordinal);
        f.Server.Requests.Where(static r => r.Method == "POST").Select(static r => r.Path.Split('/')[^3]).Distinct().Count().ShouldBe(2);
        f.Server.Requests.Where(static r => !r.Path.EndsWith("/core/users/me/", StringComparison.Ordinal)).All(static r => r.Path.Contains("/managed/blueprints/", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_broken_blueprint_fails_the_run_after_the_others_were_applied()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.EndWith("custom/groups.yaml", "error");

        // Act
        var result = await f.Run("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/groups.yaml: error", StringComparison.Ordinal);
        result.Output.ShouldContain("OK custom/apps.yaml: successful", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL 1 of 2 declared blueprint(s) did not end successful", StringComparison.Ordinal);
        f.Server.Applied.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Failures_go_to_standard_error_and_passes_and_notes_to_standard_output()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.EndWith("custom/groups.yaml", "error");
        f.Server.AddBlueprint("custom/undeclared.yaml");
        var declaration = AuthentikFixture.Declaration + "\n    - custom/absent.yaml\n";

        // Act
        var result = await f.RunStreams("blueprints", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("FAIL custom/groups.yaml: error", StringComparison.Ordinal);
        result.Error.ShouldContain("FAIL custom/absent.yaml: no such blueprint instance", StringComparison.Ordinal);
        result.Error.ShouldContain("FAIL 2 of 3 declared blueprint(s) did not end successful", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
        result.Output.ShouldContain("custom/apps.yaml: successful", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE custom/undeclared.yaml: instance is not declared (left alone)", StringComparison.Ordinal);
        result.Error.ShouldNotContain("custom/apps.yaml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_apply_is_a_failure_on_standard_error()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Refuse("custom/groups.yaml", HttpStatusCode.InternalServerError);

        // Act
        var result = await f.RunStreams("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("FAIL custom/groups.yaml: apply refused (HTTP 500)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plan_keeps_its_found_lines_and_summary_on_standard_output()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddBlueprint("custom/broken.yaml", "error");
        var declaration = AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/broken.yaml", StringComparison.Ordinal);

        // Act
        var result = await f.RunStreams("blueprints", "plan", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("FOUND custom/broken.yaml: error", StringComparison.Ordinal);
        result.Output.ShouldContain("OK 2 blueprint(s) present", StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_acknowledged_apply_that_changed_nothing_is_caught_by_the_read_back()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.IgnoreApply = true;
        f.Server.AddBlueprint("custom/stale.yaml", "error");
        var declaration = AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/stale.yaml", StringComparison.Ordinal);

        // Act
        var result = await f.Run("blueprints", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/stale.yaml: error", StringComparison.Ordinal);
        f.Server.StatusOf("custom/stale.yaml").ShouldBe("error");
    }

    [Fact]
    public async Task A_missing_declared_instance_is_a_failure_that_does_not_stop_the_others()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var declaration = AuthentikFixture.Declaration + "\n    - custom/absent.yaml\n";

        // Act
        var result = await f.Run("blueprints", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/absent.yaml: no such blueprint instance", StringComparison.Ordinal);
        f.Server.Applied.ShouldBe(["custom/groups.yaml", "custom/apps.yaml"]);
    }

    [Fact]
    public async Task A_refused_apply_is_reported_with_its_status_and_the_run_continues()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.Refuse("custom/groups.yaml", HttpStatusCode.InternalServerError);

        // Act
        var result = await f.Run("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/groups.yaml: apply refused (HTTP 500)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK custom/apps.yaml: successful", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_apply_that_fails_without_a_status_is_reported_without_one()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.ApplyFault = new HttpRequestException("connection lost");

        // Act
        var result = await f.Run("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/groups.yaml: apply refused", StringComparison.Ordinal);
        result.Output.ShouldNotContain("(HTTP", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"pk":"00000000-0000-0000-0000-000000000001","status":"successful"}""")]
    [InlineData("""{"path":"custom/groups.yaml","status":"successful"}""")]
    [InlineData("""{"pk":"00000000-0000-0000-0000-000000000001","path":"  "}""")]
    public async Task An_instance_without_an_identifier_or_a_path_is_not_in_the_documented_shape(string instance)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddRawBlueprint(System.Text.Json.Nodes.JsonNode.Parse(instance)!.AsObject());

        // Act, Assert
        var planned = await f.Run("blueprints", "plan");
        planned.ShouldNotLeakSecrets();
        planned.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task An_instance_without_a_status_reads_as_unknown_and_fails_verify()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddRawBlueprint(System.Text.Json.Nodes.JsonNode.Parse("""{"pk":"00000000-0000-0000-0000-000000000001","path":"custom/new.yaml"}""")!.AsObject());
        var declaration = AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/new.yaml", StringComparison.Ordinal);

        // Act
        var result = await f.Run("blueprints", "verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/new.yaml: unknown", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_token_applies_nothing_and_the_retry_succeeds()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act, Assert
        var refused = await f.Run("blueprints", "apply", token: "wrong-token");
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(2);
        f.Server.Applied.ShouldBeEmpty();
        f.Server.Requests.Count.ShouldBe(1);
        var applied = await f.Run("blueprints", "apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Server.Applied.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Plan_and_verify_never_post_and_differ_only_in_how_they_treat_a_failed_import()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddBlueprint("custom/broken.yaml", "error");
        var declaration = AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/broken.yaml", StringComparison.Ordinal);

        // Act
        var plan = await f.Run("blueprints", "plan", declaration);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ShouldContain("FOUND custom/broken.yaml: error", StringComparison.Ordinal);
        plan.Output.ShouldContain("OK 2 blueprint(s) present", StringComparison.Ordinal);
        var verify = await f.Run("blueprints", "verify", declaration);
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldContain("FAIL custom/broken.yaml: error", StringComparison.Ordinal);
        var verification = await f.Run("blueprints", "verify");
        verification.ShouldNotLeakSecrets();
        verification.Output.ShouldContain("OK 2 blueprint(s) verified", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain(static r => r.Method == "POST");
    }

    [Fact]
    public async Task Plan_fails_for_a_missing_declared_instance()
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var result = await f.Run("blueprints", "plan", AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/absent.yaml", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL custom/absent.yaml: no such blueprint instance", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_that_could_carry_control_text_is_not_echoed()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddBlueprint("custom/odd.yaml", "bad\u001b[31m status");
        f.Server.AddBlueprint("custom/long.yaml", new string('x', 40));
        var declaration = AuthentikFixture.Declaration.Replace("- custom/apps.yaml", "- custom/odd.yaml\n    - custom/long.yaml", StringComparison.Ordinal);

        // Act
        var result = await f.Run("blueprints", "plan", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("custom/odd.yaml: unrecognized", StringComparison.Ordinal);
        result.Output.ShouldContain("custom/long.yaml: unrecognized", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("custom/x.yaml", "not-a-guid")]
    [InlineData("custom/x.yaml", "../../etc")]
    public async Task An_instance_whose_identifier_is_not_a_GUID_is_never_placed_in_a_request_path(string path, string id)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.AddBlueprint(path, id: id);

        // Act
        var result = await f.Run("blueprints", "apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Server.Applied.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_blueprints_section_sends_nothing()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var auditOnly = AuthentikFixture.Declaration[..AuthentikFixture.Declaration.IndexOf("blueprints:", StringComparison.Ordinal)];

        // Act
        var result = await f.Run("blueprints", "apply", auditOnly);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("has no blueprints section", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }
}
