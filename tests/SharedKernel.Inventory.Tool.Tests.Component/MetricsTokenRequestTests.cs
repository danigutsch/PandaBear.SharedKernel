using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact requests the metrics token commands send and how they treat unrecognised probe answers.</summary>
public sealed class MetricsTokenRequestTests
{
    [Fact]
    public async Task Verify_sends_one_bearer_get_for_metrics_then_bodyless_posts_to_both_privileged_endpoints()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var token = fixture.Server.Issue("metrics");

        // Assert
        var verifyRun = await fixture.Verify(token);
        verifyRun.ShouldNotLeakSecrets();

        var probes = fixture.Server.Requests.Where(request => request.Path is not ("user/login" or "user/logout")).ToList();
        probes.Select(request => (request.Method, request.Path, request.Bearer)).ShouldBe(
        [
            ("GET", "dashboard/metrics/text", token),
            ("POST", "settings/get", token),
            ("POST", "admin/users/list", token)
        ]);
        probes.Skip(1).Sum(request => request.Form.Count).ShouldBe(0);
    }

    [Fact]
    public async Task Mint_creates_the_user_grants_dashboard_view_and_requests_the_named_token_with_exact_forms()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        var mintRun = await fixture.Mint();
        mintRun.ShouldNotLeakSecrets();

        // Act
        var create = fixture.Server.Requests.Where(request => request.Path == "admin/users/create").ShouldHaveSingleItem().Form;

        // Assert
        create["user"].ShouldBe("metrics");
        create["pass"].ShouldBe(MetricsTokenFixture.GeneratedPassword);
        create["displayName"].ShouldBe("Metrics scrape");
        create.Count.ShouldBe(3);
        var permission = fixture.Server.Requests.Where(request => request.Path == "admin/permissions/set").ShouldHaveSingleItem().Form;
        permission["section"].ShouldBe("Dashboard");
        permission["userPermissions"].ShouldBe("metrics|true|false|false");
        var token = fixture.Server.Requests.Where(request => request.Path == "user/createToken").ShouldHaveSingleItem().Form;
        token["user"].ShouldBe("metrics");
        token["pass"].ShouldBe(MetricsTokenFixture.GeneratedPassword);
        token["tokenName"].ShouldBe("scrape");
        token.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_discarded_token_is_revoked_by_its_first_sixteen_characters_only_and_the_user_is_deleted()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadAdministration = true;

        var mintRun = await fixture.Mint();
        mintRun.ShouldNotLeakSecrets();

        // Act
        var revoke = fixture.Server.Requests.Where(request => request.Path == "admin/sessions/delete").ShouldHaveSingleItem().Form;

        // Assert
        revoke["partialToken"].ShouldBe("fixture-metrics-");
        revoke.Count.ShouldBe(1);
        var delete = fixture.Server.Requests.Where(request => request.Path == "admin/users/delete").ShouldHaveSingleItem().Form;
        delete["user"].ShouldBe("metrics");
        delete.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_privileged_answer_on_a_failed_status_is_never_read_as_the_token_holding_rights()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["settings/get"] = (HttpStatusCode.InternalServerError, """{"status":"ok"}""");
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("UNPROVEN Technitium did not give a recognisable answer, so the token's rights were not measured.\n");
    }

    [Fact]
    public async Task An_oversized_metrics_body_is_not_a_read()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MetricsBody = new string('m', 4_194_305);
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("The token cannot read the metrics endpoint.\n");
    }

    [Fact]
    public async Task An_unrecognised_privileged_error_message_is_not_read_as_a_refusal()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.PrivilegedBody = """{"status":"error","errorMessage":"something else"}""";
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Error.ShouldBe("UNPROVEN Technitium did not give a recognisable answer, so the token's rights were not measured.\n");
    }
}
