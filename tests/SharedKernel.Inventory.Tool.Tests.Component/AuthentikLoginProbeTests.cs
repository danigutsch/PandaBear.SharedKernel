using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the requests, headers, cookies and step limit of the break-glass login check.</summary>
public sealed class AuthentikLoginProbeTests
{
    private const string ExecutorStart = "/api/v3/flows/executor/default-authentication-flow/?query=next%3D%2F";

    [Fact]
    public async Task A_three_hundred_answer_is_never_read_as_a_challenge()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"component":"ak-stage-identification","password_fields":false}""", (HttpStatusCode)300));

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL UNPROVEN: the flow executor answered HTTP 300 with something that is not a challenge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_challenge_without_a_component_is_named_as_an_empty_stage()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.Script.Enqueue(ScriptedAnswer.Reply("""{"password_fields":false}"""));

        var result = await f.Run();

        result.Output.ShouldContain("FAIL UNPROVEN: unexpected stage '' before the password stage", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unresolvable_default_flow_stops_before_any_executor_request()
    {
        using var f = new AuthentikSmokeFixture();
        f.Server.NoAuthenticationFlow = true;

        var result = await f.Run();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("UNPROVEN: cannot resolve the default flow at /flows/-/default/authentication/", StringComparison.Ordinal);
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
    public async Task The_check_gives_up_after_exactly_eight_answered_steps()
    {
        using var f = new AuthentikSmokeFixture();

        var result = await f.Run(AuthentikSmokeFixture.Declaration.Replace("user: akadmin", "user: nobody", StringComparison.Ordinal));

        result.Output.ShouldContain("did not converge in 8 steps", StringComparison.Ordinal);
        f.Server.Exchanges.Count(static exchange => exchange.Method == "POST").ShouldBe(8);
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
