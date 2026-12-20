using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the one operator transport and the bounded request that every service client shares.</summary>
public sealed class OperatorHttpTests
{
    [Fact]
    public void The_transport_follows_no_redirect_keeps_no_cookie_uses_no_proxy_and_checks_revocation()
    {
        // Act
        using var handler = OperatorHttp.Handler();

        // Assert
        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.UseCookies.ShouldBeFalse();
        handler.UseProxy.ShouldBeFalse();
        handler.CheckCertificateRevocationList.ShouldBeTrue();
    }

    [Theory]
    [InlineData("http://127.0.0.1:5380/")]
    [InlineData(null)]
    public void A_client_leaves_the_deadline_to_its_requests(string? origin)
    {
        // Act
        using var http = OperatorHttp.Client(null, origin);

        var address = http.BaseAddress?.AbsoluteUri;

        // Assert
        address.ShouldBe(origin);
        http.Timeout.ShouldBe(Timeout.InfiniteTimeSpan);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(1, null)]
    public async Task A_body_is_read_only_up_to_its_bound(int bound, int? expected)
    {
        // Arrange
        using var handler = new RespondingHandler(_ => (HttpStatusCode.OK, "{}"));
        using var http = new HttpClient(handler, disposeHandler: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/");

        // Act
        var read = await OperatorHttp.Send(http, request, TimeSpan.FromSeconds(5), _ => bound, static (_, body) => body?.Length, TestContext.Current.CancellationToken);

        // Assert
        read.ShouldBe(expected);
    }

    [Fact]
    public async Task A_request_that_got_no_answer_is_null()
    {
        // Arrange
        using var handler = new ThrowingHandler(new HttpRequestException("refused"));
        using var http = new HttpClient(handler, disposeHandler: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/");

        // Act
        var answer = await OperatorHttp.TrySend(http, request, TimeSpan.FromSeconds(5), _ => null, static (response, _) => response.StatusCode.ToString(), TestContext.Current.CancellationToken);

        // Assert
        answer.ShouldBeNull();
    }

    [Fact]
    public void Only_a_failed_connection_or_a_passed_deadline_is_no_answer()
    {
        // Arrange
        using var cancelled = new CancellationTokenSource();

        // Act
        cancelled.Cancel();

        // Assert
        OperatorHttp.NoAnswer(new HttpRequestException(), CancellationToken.None).ShouldBeTrue();
        OperatorHttp.NoAnswer(new IOException(), CancellationToken.None).ShouldBeTrue();
        OperatorHttp.NoAnswer(new OperationCanceledException(), CancellationToken.None).ShouldBeTrue();
        OperatorHttp.NoAnswer(new OperationCanceledException(), cancelled.Token).ShouldBeFalse();
        OperatorHttp.NoAnswer(new InvalidDataException(), CancellationToken.None).ShouldBeFalse();
    }
}
