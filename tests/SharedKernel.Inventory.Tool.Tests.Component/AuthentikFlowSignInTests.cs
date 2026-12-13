using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the requests, headers, cookies and limits of the flow sign-in that answers no second factor.</summary>
public sealed class AuthentikFlowSignInTests
{
    private const string ExecutorStart = "/api/v3/flows/executor/default-authentication-flow/?query=next%3D%252F";

    [Fact]
    public async Task A_three_hundred_answer_is_never_read_as_a_challenge()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification","password_fields":false}""", (HttpStatusCode)300));

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: the flow executor answered HTTP 300, not a challenge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_challenge_without_a_component_is_named_as_an_empty_stage()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"password_fields":false}"""));

        var result = await f.Run();

        result.Output.ShouldContain("FAIL REJECTED: the flow asks for '', a stage this check never answers", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unresolvable_default_flow_stops_before_any_executor_request()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.NoAuthenticationFlow = true;

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: the default authentication flow could not be resolved from the redirect of /flows/-/default/authentication/", StringComparison.Ordinal);
        f.Server.Exchanges.ShouldNotContain(static exchange => exchange.Path.StartsWith("/api/v3/flows/executor/default-authentication", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_executor_is_started_with_the_encoded_next_target_and_a_JSON_accept_header_without_cookies()
    {
        using var f = new AuthentikSmokeFixture();

        await f.Run();

        var start = f.Server.Exchanges.First(static exchange => exchange.Path.StartsWith("/api/v3/flows/executor/default-authentication", StringComparison.Ordinal));
        start.Method.ShouldBe("GET");
        start.Path.ShouldBe(ExecutorStart);
        start.Accept.ShouldBe("application/json");
        start.Cookie.ShouldBeNull();
    }

    [Fact]
    public async Task Later_requests_carry_the_flow_cookies_and_each_post_echoes_the_csrf_cookie()
    {
        using var f = new AuthentikSmokeFixture();

        await f.Run();

        var posts = f.Server.Exchanges.Where(static exchange => exchange.Method == "POST").ToList();
        posts.Count.ShouldBe(2);
        posts.Where(static post => !(post.Cookie != null && post.Cookie.Contains("authentik_flow=flow-1", StringComparison.Ordinal) && post.Csrf == "csrf-flow-1" && post.Accept == "application/json")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_post_without_a_csrf_cookie_sends_an_empty_csrf_header()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification","password_fields":false}"""));

        await f.Run();

        var post = f.Server.Exchanges.Where(static exchange => exchange.Method == "POST").First();
        post.Csrf.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_redirect_loop_inside_the_executor_is_cut_off_after_exactly_twenty_steps()
    {
        using var f = new AuthentikSmokeFixture();
        for (var redirect = 0; redirect < 25; redirect++)
        {
            f.Server.Script.Enqueue(ScriptedAnswer.Found("/api/v3/flows/executor/default-authentication-flow/"));
        }

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: the authentication flow did not converge in 20 steps", StringComparison.Ordinal);
        f.Server.Script.Count.ShouldBe(4);
    }

    [Fact]
    public async Task A_redirect_to_the_executor_of_another_origin_is_never_requested()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Found("https://app.test/api/v3/flows/executor/default-authentication-flow/"));

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: A request would have left the declared origin.", StringComparison.Ordinal);
        f.Upstream.ShouldHaveSingleItem().Path.ShouldBe("/");
    }

    [Theory]
    [InlineData("""{"component":7}""")]
    [InlineData("""{"component":["ak-stage-password"]}""")]
    public async Task A_challenge_of_the_wrong_shape_is_unproven(string challenge)
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(challenge));

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: an answer did not have the shape", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"component":"ak-stage-identification"}""", "FAIL UNPROVEN: authentik asked for the account again instead of advancing past akadmin")]
    [InlineData("""{"component":""}""", "FAIL REJECTED: the flow asks for '', a stage this check never answers")]
    [InlineData("""{"component":"ak-stage-access-denied"}""", "FAIL REJECTED: the flow was denied at ak-stage-access-denied")]
    public async Task An_answer_after_the_password_that_is_no_further_stage_never_proves_the_password(string answer, string expected)
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification"}"""));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-password"}"""));
        f.Server.Script.Enqueue(ScriptedAnswer.Reply(answer));

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        result.Output.ShouldNotContain("password accepted", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expired_session_cookie_is_dropped_and_never_sent_again()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.ExpireSessionCookieOnLogout = true;

        var result = await f.Run();

        result.ExitCode.ShouldBe(0, result.Output);
        var last = f.Server.Exchanges.Last(static exchange => exchange.Path == "/api/v3/core/users/me/");
        last.Cookie.ShouldNotBeNull();
        last.Cookie.ShouldNotContain("authentik_session", StringComparison.Ordinal);
    }
}
