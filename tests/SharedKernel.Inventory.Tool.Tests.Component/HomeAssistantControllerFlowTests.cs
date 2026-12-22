using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the ordering, custody, retry and independent readback contracts of Home Assistant onboarding.</summary>
public sealed class HomeAssistantControllerFlowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Resumes_the_observed_steps_and_requires_a_fresh_owner_readback(bool create)
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        if (create)
        {
            f.Steps("user", "core_config", "analytics", "integration");
            f.Reply("""{"auth_code":"private-code"}""");
            f.Exchange("initial");
        }
        else
        {
            f.Steps("analytics", "integration");
            f.Login("initial");
        }
        f.Reply("{}");
        if (create)
        { f.Reply("{}"); }
        f.Reply("{}");
        f.Reply("""{"auth_code":"unused"}""");
        f.Login("readback");
        f.Steps();
        f.Reply(HomeAssistantOnboardingFixture.Desired);
        f.Reply("");
        f.Reply("");

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Sessions.ShouldBe([("access-initial", false), ("access-initial", true), ("access-readback", false)]);
        var http = f.Http.Requests;
        var createCalls = http.Where(r => r.PathAndQuery == "/api/onboarding/users").ToArray();
        if (create)
        {
            var creation = createCalls.ShouldHaveSingleItem();
            JsonNode.Parse(creation.Body!)!["username"]!.GetValue<string>().ShouldBe("emergency");
            creation.Message.Headers.Authorization.ShouldBeNull();
        }
        else
        { createCalls.ShouldBeEmpty(); }
        var steps = http.Where(r => r.PathAndQuery.StartsWith("/api/onboarding/", StringComparison.Ordinal) && r.PathAndQuery != "/api/onboarding/users").ToArray();
        steps.Select(r => r.PathAndQuery.Split('/')[^1]).ShouldBe(create ? ["core_config", "analytics", "integration"] : ["analytics", "integration"]);
        steps.All(r => r.Message.Headers.Authorization?.Parameter == "access-initial").ShouldBeTrue();
        http.Where(r => r.PathAndQuery == "/api/config").Select(r => r.Message.Headers.Authorization?.Parameter).ShouldBe(["access-initial", "access-readback"]);
        http.TakeLast(2).Select(r => r.Body).ShouldBe(["action=revoke&token=refresh-initial", "action=revoke&token=refresh-readback"]);
    }

    [Theory]
    [InlineData("plan", true, 0)]
    [InlineData("verify", true, 1)]
    [InlineData("plan", false, 0)]
    [InlineData("verify", false, 1)]
    public async Task Read_modes_report_only_drift_and_never_request_a_configuration_write(string mode, bool newOwner, int expected)
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        if (newOwner)
        { f.Steps("user", "integration"); }
        else
        {
            f.Steps();
            f.Login("one");
            f.Reply(HomeAssistantOnboardingFixture.Desired.Replace("35,", "34,", StringComparison.Ordinal));
            f.Reply("");
        }

        // Act
        var result = await f.Run(mode);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(expected);
        result.Output.ShouldContain(newOwner ? "user" : "elevation", StringComparison.Ordinal);
        f.Sessions.Any(s => s.Update).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, true, 0)]
    [InlineData(false, true, 2)]
    [InlineData(true, false, 2)]
    public async Task A_missing_onboarding_route_after_restart_requires_the_owner_and_the_loaded_component(bool loaded, bool owner, int expected)
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        f.Reply("private", HttpStatusCode.NotFound);
        f.Login("one");
        if (owner)
        { f.Reply(loaded ? HomeAssistantOnboardingFixture.Desired : HomeAssistantOnboardingFixture.Desired.Replace("onboarding", "api", StringComparison.Ordinal)); }
        f.Reply("");

        // Act
        var result = await f.Run("verify", owner: owner);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(expected);
        f.Http.Requests[^1].Body.ShouldBe("action=revoke&token=refresh-one");
    }

    [Fact]
    public async Task Independent_readback_must_detect_an_acknowledged_but_ineffective_update()
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        f.Steps();
        f.Login("one");
        f.Reply("{}");
        f.Login("two");
        f.Steps();
        f.Reply("{}");
        f.Reply("");
        f.Reply("");

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Sessions.ShouldContain(("access-one", true));
    }

    [Theory]
    [InlineData("""{"flow_id":"../private"}""", null)]
    [InlineData("""{"flow_id":"123abc"}""", """{"type":"abort","reason":"private"}""")]
    [InlineData("""{"flow_id":"123abc"}""", """{"type":"form","errors":{"base":"invalid_auth"}}""")]
    public async Task A_refused_or_malformed_login_flow_ends_before_any_owner_session(string start, string? result)
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        f.Steps();
        f.Reply(start);
        if (result is not null)
        { f.Reply(result); }

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(2);
        f.Sessions.ShouldBeEmpty();
        f.Http.Requests.Count.ShouldBe(result is null ? 2 : 3);
        f.Http.Requests.ShouldNotContain(r => r.PathAndQuery == "/auth/token");
    }

    [Fact]
    public async Task A_grant_that_the_appliance_declines_to_revoke_fails_an_otherwise_clean_run()
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        f.Steps();
        f.Login("one");
        f.Reply(HomeAssistantOnboardingFixture.Desired);
        f.Reply("private", HttpStatusCode.InternalServerError);

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("No changes.", StringComparison.Ordinal);
        f.Http.Requests[^1].Body.ShouldBe("action=revoke&token=refresh-one");
    }

    [Theory]
    [InlineData("[{}]")]
    [InlineData("[]")]
    [InlineData("""[{"step":"user","done":false},{"step":"user","done":true}]""")]
    [InlineData("""[{"step":"user","done":"false"}]""")]
    [InlineData("""[{"step":"unknown","done":true}]""")]
    [InlineData("{}")]
    public async Task Incomplete_or_ambiguous_evidence_stops_before_owner_creation(string upstream)
    {
        // Arrange
        using var f = new HomeAssistantOnboardingFixture();
        f.Reply(upstream);

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(2);
        f.Http.Requests.Count.ShouldBe(1);
    }
}
