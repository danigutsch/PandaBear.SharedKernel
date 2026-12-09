using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the break-glass check judges each answer that the flow executor can give, so that an answer it cannot read is never a pass.</summary>
public sealed class AuthentikSmokeFlowTests
{
    private const string Identification = """{"component":"ak-stage-identification","password_fields":false}""";
    private const string Password = """{"component":"ak-stage-password"}""";

    [Fact]
    public async Task An_executor_error_status_is_unproven_and_never_a_pass()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"detail":"boom"}""", HttpStatusCode.InternalServerError));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: the flow executor answered HTTP 500 with something that is not a challenge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_executor_answer_that_is_not_a_challenge_is_unproven()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("<html>not json</html>"));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: the flow executor answered HTTP 200 with something that is not a challenge: <html>not json</html>", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ak-stage-access-denied")]
    [InlineData("ak-stage-flow-error")]
    public async Task A_denied_flow_is_rejected_by_name(string component)
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply($$"""{"component":"{{component}}","error_message":"Access denied"}"""));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL REJECTED: flow denied at {component}: Access denied", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_stage_that_prompts_again_without_an_error_is_rejected()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("REJECTED: authentik re-prompted for the akadmin password instead of advancing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_at_the_identification_stage_is_named()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification","response_errors":{"uid_field":[{"string":"unknown"}]}}"""));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("at the identification stage", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stage_the_check_does_not_know_before_the_password_is_unproven()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-consent"}"""));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: unexpected stage 'ak-stage-consent' before the password stage", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_that_leaves_the_executor_before_the_password_is_unproven()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Found("https://elsewhere.test/login"));
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: the flow left the executor for 'https://elsewhere.test/login' before the password was ever submitted", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_between_stages_is_followed_inside_the_executor_and_a_redirect_after_the_password_completes_the_flow()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Found("/api/v3/flows/executor/default-authentication-flow/"));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));
        f.Server.Script.Enqueue(ScriptedAnswer.Found("https://app.test/"));
        var result = await f.Run();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK akadmin password accepted (flow completed, redirect to https://app.test/); the session it opened was ended again", StringComparison.Ordinal);
        f.Upstream.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_flow_that_stops_answering_midway_is_unproven()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reset());
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: akadmin was never authenticated: the flow executor gave no answer within the deadline", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_that_is_somebody_else_is_rejected_even_when_the_flow_reports_success()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.MeUser = "intruder";
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("REJECTED: the flow reported success but the session is 'intruder', not 'akadmin'", StringComparison.Ordinal);
        f.Server.Sessions.ShouldBe(0);
    }

    [Fact]
    public async Task A_discovery_document_whose_endpoints_are_on_another_origin_fails()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Jwks = "https://elsewhere.test/jwks/";
        var result = await f.Run();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the authorization endpoint, token endpoint or signing keys are not on the declared origin 'https://auth.test/'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_that_does_not_bounce_to_the_authorization_endpoint_fails_forward_authentication()
    {
        using var f = new AuthentikSmokeFixture();
        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("https://app.test/\n", "https://app.test/\n  - https://other.test/\n", StringComparison.Ordinal));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("OK https://app.test/ -> 302", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL https://other.test/: an anonymous request got HTTP 404", StringComparison.Ordinal);
    }
}
