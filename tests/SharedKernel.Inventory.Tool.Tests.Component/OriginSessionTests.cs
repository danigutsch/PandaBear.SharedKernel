using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the cookie jar, the headers and the origin pin of the session that every recovery request goes through.</summary>
public sealed class OriginSessionTests
{
    private static readonly Uri Origin = new("https://auth.test");

    [Fact]
    public async Task Cookies_are_kept_sent_together_replaced_and_removed_when_cleared_or_malformed()
    {
        // Arrange
        var seen = new List<CapturedRequest>();
        var answers = new Queue<string[]>([["a=1; Path=/", "b=2; Path=/"], ["a=3; Path=/"], ["b=; Path=/"], ["a=gone; Max-Age=0; Path=/"], ["bare"], []]);
        using var harness = new SmokeClientHarness(request =>
        {
            seen.Add(CapturedRequest.From(request, string.Empty));
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            foreach (var cookie in answers.Dequeue())
            {
                response.Headers.TryAddWithoutValidation("Set-Cookie", cookie);
            }

            return response;
        });
        var session = new OriginSession(harness.Client(TimeSpan.FromSeconds(5)), Origin);

        // Act
        for (var request = 0; request < 6; request++)
        {
            await session.Get("/x", null, TestContext.Current.CancellationToken);
        }

        // Assert
        seen.Select(static request => request.Header("Cookie")).ToArray().ShouldBe([null, "a=1; b=2", "a=3; b=2", "a=3", null, null]);
        session.Cookie("a").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_get_asks_for_JSON_unless_the_caller_asked_for_something_else_and_a_JSON_post_carries_the_flow_token_and_the_jar()
    {
        // Arrange
        var seen = new List<CapturedRequest>();
        using var harness = new SmokeClientHarness(async (request, ct) =>
        {
            seen.Add(CapturedRequest.From(request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct)));
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.TryAddWithoutValidation("Set-Cookie", "authentik_csrf=token-1; Path=/");
            return response;
        });
        var session = new OriginSession(harness.Client(TimeSpan.FromSeconds(5)), Origin);
        await session.Get("/x", null, TestContext.Current.CancellationToken);
        await session.Get("/y", new Dictionary<string, string> { ["Accept"] = "text/html" }, TestContext.Current.CancellationToken);
        await session.PostJson("/z", """{"k":"v"}""", TestContext.Current.CancellationToken);

        // Act
        await session.PostForm("/f", [new("a", "1"), new("b", "2 3")], null, TestContext.Current.CancellationToken);

        // Assert
        seen.Select(static request => request.Header("Accept")).ToArray().ShouldBe(["application/json", "text/html", "application/json", null]);
        seen[2].Body.ShouldBe("""{"k":"v"}""");
        (seen[2].Header("X-authentik-CSRF"), seen[2].Header("Cookie"), seen[2].Header("Content-Type")).ShouldBe(("token-1", "authentik_csrf=token-1", "application/json; charset=utf-8"));
        seen[1].Header("X-authentik-CSRF").ShouldBeNull();
        (seen[3].Header("Cookie"), seen[3].Header("X-authentik-CSRF"), seen[3].Body).ShouldBe((null, null, "a=1&b=2+3"));
    }

    [Theory]
    [InlineData("https://auth.test/x", true)]
    [InlineData("/x?y=1", true)]
    [InlineData("x", true)]
    [InlineData("http://auth.test/x", false)]
    [InlineData("https://auth.test:8443/x", false)]
    [InlineData("https://other.test/x", false)]
    [InlineData("https://user@auth.test/x", false)]
    [InlineData("https://auth.test/x#frag", false)]
    [InlineData("//other.test/x", false)]
    public async Task A_request_is_sent_only_to_the_declared_origin(string target, bool allowed)
    {
        // Arrange
        var count = 0;
        using var harness = new SmokeClientHarness(_ =>
        {
            count++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var session = new OriginSession(harness.Client(TimeSpan.FromSeconds(5)), Origin);

        // Act
        if (allowed)
        {
            await session.Get(target, null, TestContext.Current.CancellationToken);
            count.ShouldBe(1);
            return;
        }

        // Assert
        await new Func<Task>(async () => await session.Get(target, null, TestContext.Current.CancellationToken)).ShouldThrow<RecoveryRefusal>();
        await new Func<Task>(async () => await session.PostJson(target, "{}", TestContext.Current.CancellationToken)).ShouldThrow<RecoveryRefusal>();
        await new Func<Task>(async () => await session.PostForm(target, [], null, TestContext.Current.CancellationToken)).ShouldThrow<RecoveryRefusal>();
        count.ShouldBe(0);
    }

    [Fact]
    public void A_target_may_name_another_origin_without_being_requested_and_is_recognised_as_not_own()
    {
        // Arrange
        using var harness = new SmokeClientHarness(static _ => new HttpResponseMessage(HttpStatusCode.OK));
        var session = new OriginSession(harness.Client(TimeSpan.FromSeconds(5)), Origin);

        // Act, Assert
        session.Target("https://app.test/callback?code=1").AbsoluteUri.ShouldBe("https://app.test/callback?code=1");
        session.Target("/local").AbsoluteUri.ShouldBe("https://auth.test/local");
        session.IsOwn(session.Target("https://app.test/callback")).ShouldBeFalse();
        session.IsOwn(session.Target("/local")).ShouldBeTrue();
        session.IsOwn(session.Target("https://auth.test:8443/x")).ShouldBeFalse();
        session.Origin.ShouldBe(Origin);
    }
}
