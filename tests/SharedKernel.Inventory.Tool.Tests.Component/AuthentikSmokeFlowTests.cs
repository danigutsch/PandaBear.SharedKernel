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
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"detail":"boom"}""", HttpStatusCode.InternalServerError));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the flow executor answered HTTP 500, not a challenge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_executor_answer_that_is_not_a_challenge_is_unproven()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("<html>not json</html>"));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN the flow executor answered HTTP 200, not a challenge", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ak-stage-access-denied")]
    [InlineData("ak-stage-flow-error")]
    public async Task A_denied_flow_is_rejected_by_name(string component)
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply($$"""{"component":"{{component}}","error_message":"Access denied"}"""));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL the flow was denied at {component}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_stage_that_prompts_again_without_an_error_is_rejected()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL authentik asked for the akadmin password again instead of advancing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refusal_at_the_identification_stage_is_named()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification","response_errors":{"uid_field":[{"string":"unknown"}]}}"""));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL authentik refused the akadmin credential in the flow (identification stage)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stage_the_check_does_not_know_before_the_password_is_rejected()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-consent"}"""));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the flow asks for 'ak-stage-consent', a stage this check never answers", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_that_leaves_the_executor_before_the_password_is_unproven()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Found("https://elsewhere.test/login"));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN A request would have left the declared origin.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_between_stages_is_followed_inside_the_executor_and_a_redirect_after_the_password_must_have_opened_the_session()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Found("/api/v3/flows/executor/default-authentication-flow/"));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Password));
        f.Server.Script.Enqueue(ScriptedAnswer.Found("/if/user/"));

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the flow completed but the session identifies '', not 'akadmin'", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain(static request => request.Path == "/if/user/");
    }

    [Fact]
    public async Task A_flow_that_stops_answering_midway_is_unproven()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(Identification));
        f.Server.Script.Enqueue(ScriptedAnswer.Reset());

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN akadmin was not signed in: the flow executor gave no answer within the deadline", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_session_that_is_somebody_else_is_rejected_even_when_the_flow_reports_success()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.MeUser = "intruder";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the flow completed but the session identifies 'intruder', not 'akadmin'", StringComparison.Ordinal);
        f.Server.Sessions.ShouldBe(0);
    }

    [Fact]
    public async Task A_discovery_document_whose_endpoints_are_on_another_origin_fails()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();
        f.Server.Jwks = "https://elsewhere.test/jwks/";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the authorization endpoint, token endpoint or signing keys are not on the declared origin 'https://auth.test/'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_that_does_not_bounce_to_the_authorization_endpoint_fails_forward_authentication()
    {
        // Arrange
        using var f = new AuthentikSmokeFixture();

        // Act
        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("https://app.test/\n", "https://app.test/\n  - https://other.test/\n", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("OK https://app.test/ -> 302", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL https://other.test/: an anonymous request got HTTP 404", StringComparison.Ordinal);
    }
}
