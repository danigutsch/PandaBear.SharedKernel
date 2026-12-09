using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the client reports redirects, cookies and oversized bodies, and what it excerpts into a finding.</summary>
public sealed class SmokeClientTests
{
    [Fact]
    public async Task A_relative_redirect_is_resolved_against_the_request_and_never_followed()
    {
        var seen = new List<string>();
        using var handler = new DelegateHttpMessageHandler(request =>
        {
            seen.Add(request.RequestUri!.AbsoluteUri);
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.TryAddWithoutValidation("Location", "/next");
            return response;
        });
        using var http = new HttpClient(handler, disposeHandler: false);
        var answer = await new SmokeClient(http, TimeSpan.FromSeconds(5), "probe").Get(new Uri("https://a.test/start"), null, TestContext.Current.CancellationToken);
        answer.IsRedirect.ShouldBeTrue();
        answer.Location.ShouldBe(new Uri("https://a.test/next"));
        seen.ShouldHaveSingleItem().ShouldBe("https://a.test/start");
    }

    [Fact]
    public async Task Cookies_are_reported_as_pairs_and_an_expired_cookie_as_an_empty_value()
    {
        using var handler = new DelegateHttpMessageHandler(static _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.Add("Set-Cookie", "a=1; Path=/; HttpOnly");
            response.Headers.Add("Set-Cookie", "b=2; Max-Age=0; Path=/");
            return response;
        });
        using var http = new HttpClient(handler, disposeHandler: false);
        var answer = await new SmokeClient(http, TimeSpan.FromSeconds(5), "probe").Get(new Uri("https://a.test/"), null, TestContext.Current.CancellationToken);
        answer.Cookies.ShouldBe(["a=1", "b="]);
    }

    [Fact]
    public async Task A_body_over_the_limit_is_dropped_and_the_status_is_kept_and_a_post_sends_its_content_with_the_headers()
    {
        var sent = new List<(string Method, string? Header)>();
        using var handler = new DelegateHttpMessageHandler(request =>
        {
            sent.Add((request.Method.Method, request.Headers.TryGetValues("X-Probe", out var values) ? string.Concat(values) : null));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x', 300_000)) };
        });
        using var http = new HttpClient(handler, disposeHandler: false);
        var client = new SmokeClient(http, TimeSpan.FromSeconds(5), "probe");
        using var content = new StringContent("{}");
        var answer = await client.Post(new Uri("https://a.test/"), content, new Dictionary<string, string> { ["X-Probe"] = "yes" }, TestContext.Current.CancellationToken);
        answer.Status.ShouldBe(200);
        answer.Body.ShouldBeEmpty();
        sent.ShouldHaveSingleItem().ShouldBe(("POST", "yes"));
    }

    [Fact]
    public void An_excerpt_is_short_printable_and_free_of_secrets()
    {
        var text = SmokeText.Excerpt("line\none secret-value " + new string('y', 400), "secret-value", string.Empty);
        text.Length.ShouldBeLessThanOrEqualTo(200);
        text.ShouldNotContain("secret-value", StringComparison.Ordinal);
        text.ShouldNotContain('\n');
        text.ShouldStartWith("line one ***", StringComparison.Ordinal);
        SmokeText.Status(0).ShouldBe("no answer within the deadline, or the connection failed");
        SmokeText.Status(503).ShouldBe("HTTP 503");
    }

    [Theory]
    [InlineData(301, true)]
    [InlineData(302, true)]
    [InlineData(303, true)]
    [InlineData(307, true)]
    [InlineData(308, true)]
    [InlineData(200, false)]
    [InlineData(304, false)]
    [InlineData(0, false)]
    public void Only_the_redirect_statuses_are_redirects(int status, bool redirect)
        => new SmokeAnswer(status, null, string.Empty, []).IsRedirect.ShouldBe(redirect);
}
