using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves what the shared request client sends, what it keeps of the answer, and which failures it reads as "no answer" instead of hiding.</summary>
public sealed class SmokeClientTests
{
    private static readonly Uri Url = new("https://client.test/path?q=1");

    [Fact]
    public async Task A_get_sends_the_agent_and_every_extra_header_and_returns_the_status_location_body_and_headers()
    {
        // Arrange
        HttpRequestMessage? seen = null;
        using var http = new SmokeClientHarness(request =>
        {
            seen = request;
            var response = new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("body-text", Encoding.UTF8, "text/plain") };
            response.Headers.Location = new Uri("/next", UriKind.Relative);
            response.Headers.TryAddWithoutValidation("X-Answer", "one");
            response.Headers.TryAddWithoutValidation("Set-Cookie", "a=b; Path=/");
            return response;
        });

        // Act
        var answer = await http.Client(TimeSpan.FromSeconds(5)).Get(Url, new Dictionary<string, string> { ["X-Extra"] = "extra-value" }, TestContext.Current.CancellationToken);

        // Assert
        seen!.Headers.UserAgent.ToString().ShouldBe("agent-one/1");
        seen.Headers.GetValues("X-Extra").ShouldHaveSingleItem().ShouldBe("extra-value");
        seen.Method.ShouldBe(HttpMethod.Get);
        answer.Status.ShouldBe(302);
        answer.Location!.AbsoluteUri.ShouldBe("https://client.test/next");
        answer.Body.ShouldBe("body-text");
        answer.Header("X-Answer").ShouldBe("one");
        answer.Header("Content-Type").ShouldStartWith("text/plain", StringComparison.Ordinal);
        answer.Header("Set-Cookie").ShouldBeNull();
        answer.Cookies.ShouldHaveSingleItem().ShouldBe("a=b");
        answer.Raw.ShouldBe(Encoding.UTF8.GetBytes("body-text"));
    }

    [Fact]
    public async Task A_propfind_asks_for_depth_zero_and_no_property_and_keeps_the_callers_own_headers()
    {
        // Arrange
        HttpRequestMessage? seen = null;
        var body = string.Empty;
        using var http = new SmokeClientHarness(async (request, ct) =>
        {
            seen = request;
            body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.MultiStatus);
        });

        // Act
        var answer = await http.Client(TimeSpan.FromSeconds(5)).PropFind(Url, new Dictionary<string, string> { ["Authorization"] = "Basic abc" }, TestContext.Current.CancellationToken);

        // Assert
        answer.Status.ShouldBe(207);
        seen!.Method.Method.ShouldBe("PROPFIND");
        seen.Headers.GetValues("Depth").ShouldHaveSingleItem().ShouldBe("0");
        seen.Headers.GetValues("Authorization").ShouldHaveSingleItem().ShouldBe("Basic abc");
        seen.Content!.Headers.ContentType!.ToString().ShouldBe("application/xml; charset=utf-8");
        body.ShouldBe("""<?xml version="1.0"?><propfind xmlns="DAV:"><prop/></propfind>""");
    }

    [Fact]
    public async Task A_propfind_without_headers_still_sends_depth_zero()
    {
        // Arrange
        HttpRequestMessage? seen = null;
        using var http = new SmokeClientHarness(request =>
        {
            seen = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        // Act
        await http.Client(TimeSpan.FromSeconds(5)).PropFind(Url, null, TestContext.Current.CancellationToken);

        // Assert
        seen!.Headers.GetValues("Depth").ShouldHaveSingleItem().ShouldBe("0");
    }

    [Fact]
    public async Task A_cookie_that_is_cleared_is_reported_as_an_empty_value()
    {
        // Arrange
        using var http = new SmokeClientHarness(static _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.TryAddWithoutValidation("Set-Cookie", "session=gone; Path=/; Max-Age=0");
            return response;
        });

        // Act, Assert
        var sessionResponse = await http.Client(TimeSpan.FromSeconds(5)).Get(Url, null, TestContext.Current.CancellationToken);
        sessionResponse.Cookies.ShouldHaveSingleItem().ShouldBe("session=");
    }

    [Fact]
    public async Task A_connection_failure_or_a_deadline_reads_as_no_answer_with_an_empty_body()
    {
        // Arrange
        using var broken = new SmokeClientHarness(static _ => throw new HttpRequestException("refused"));

        // Act
        var silent = await broken.Client(TimeSpan.FromSeconds(5)).Get(Url, null, TestContext.Current.CancellationToken);

        // Assert
        (silent.Status, silent.Body, silent.Location, silent.Cookies.Count, silent.Raw).ShouldBe((0, string.Empty, null, 0, null));
        using var slow = new SmokeClientHarness(static async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        });
        var slowResponse = await slow.Client(TimeSpan.FromMilliseconds(50)).Get(Url, null, TestContext.Current.CancellationToken);
        slowResponse.Status.ShouldBe(0);
        using var truncated = new SmokeClientHarness(static _ => throw new IOException("reset"));
        var truncatedResponse = await truncated.Client(TimeSpan.FromSeconds(5)).Get(Url, null, TestContext.Current.CancellationToken);
        truncatedResponse.Status.ShouldBe(0);
    }

    [Fact]
    public async Task A_cancelled_caller_and_an_unexpected_failure_are_not_hidden()
    {
        // Arrange
        using var slow = new SmokeClientHarness(static async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        });
        using var cancel = new CancellationTokenSource();

        // Act
        await cancel.CancelAsync();

        // Assert
        await new Func<Task>(async () => await slow.Client(TimeSpan.FromSeconds(5)).Get(Url, null, cancel.Token)).ShouldThrow<TaskCanceledException>();
        using var faulty = new SmokeClientHarness(static _ => throw new InvalidOperationException("bug"));
        await new Func<Task>(async () => await faulty.Client(TimeSpan.FromSeconds(5)).Get(Url, null, TestContext.Current.CancellationToken)).ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task A_body_over_the_limit_is_not_kept()
    {
        // Arrange
        using var http = new SmokeClientHarness(static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[20]) });

        // Act
        var answer = await http.Client(TimeSpan.FromSeconds(5), 10).Get(Url, null, TestContext.Current.CancellationToken);

        // Assert
        (answer.Status, answer.Body, answer.Raw).ShouldBe((200, string.Empty, null));
    }
}
