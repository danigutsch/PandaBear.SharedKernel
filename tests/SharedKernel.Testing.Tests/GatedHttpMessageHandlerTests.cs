using SharedKernel.Testing.Http;
using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the gated HTTP message handler.</summary>
[TestScope(TestScope.Unit)]
public sealed class GatedHttpMessageHandlerTests
{
    private static readonly Uri BaseAddress = new("https://example.test/");

    [Fact]
    public static async Task Gated_handler_records_an_arriving_request_and_holds_it_until_released()
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler();
        using var client = new HttpClient(handler);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "token");

        // Act
        var send = client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        var arrived = await handler.WaitForRequests(1, TestContext.Current.CancellationToken);
        var completedWhileClosed = send.IsCompleted;
        var pendingWhileClosed = handler.PendingCount;
        handler.Release();
        using var response = await send;

        // Assert
        completedWhileClosed.ShouldBeFalse();
        pendingWhileClosed.ShouldBe(1);
        arrived.ShouldHaveSingleItem().Message.Headers.Authorization.ShouldNotBeNull().ToString().ShouldBe("Bearer token");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.PendingCount.ShouldBe(0);
    }

    [Fact]
    public static async Task Gated_handler_lets_later_requests_through_once_released()
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler();
        using var client = new HttpClient(handler);
        handler.Release();

        // Act
        using var first = await client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        using var second = await client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);

        // Assert
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public static async Task Gated_handler_cancels_a_held_request_without_reaching_the_inner_handler()
    {
        // Arrange
        using var inner = new RecordingHttpMessageHandler();
        using var handler = new GatedHttpMessageHandler(inner);
        using var client = new HttpClient(handler, disposeHandler: false);
        using var cancellation = new CancellationTokenSource();
        var send = client.GetAsync(BaseAddress, cancellation.Token);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>(async () => await send);
        handler.PendingCount.ShouldBe(0);
        inner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public static async Task Gated_handler_forwards_released_requests_to_the_inner_handler()
    {
        // Arrange
        using var inner = new RoutingHttpMessageHandler();
        inner.Map(HttpMethod.Get, "/ready", HttpStatusCode.NoContent);
        using var handler = new GatedHttpMessageHandler(inner);
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        var send = client.GetAsync(new Uri("/ready", UriKind.Relative), TestContext.Current.CancellationToken);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);

        // Act
        handler.Release();
        using var response = await send;

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        inner.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public static async Task Gated_handler_fails_held_requests_when_disposed()
    {
        // Arrange
        var handler = new GatedHttpMessageHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        var send = client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);

        // Act
        handler.Dispose();

        // Assert
        await ShouldAssertionExtensions.ShouldThrow<ObjectDisposedException>(async () => await send);
    }

    [Fact]
    public static void Gated_handler_releases_synchronous_sends()
    {
        // Arrange
        using var inner = new RecordingHttpMessageHandler(HttpStatusCode.Accepted);
        using var handler = new GatedHttpMessageHandler(inner);
        using var client = new HttpClient(handler, disposeHandler: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseAddress);
        handler.Release();

        // Act
        using var response = client.Send(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public static async Task A_match_predicate_holds_only_the_requests_it_accepts()
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler
        {
            Match = request => request.RequestUri!.AbsolutePath.EndsWith("/reviews", StringComparison.Ordinal),
        };
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = BaseAddress };
        using var other = await client.GetAsync(new Uri("/other", UriKind.Relative), TestContext.Current.CancellationToken);

        // Act
        var held = client.GetAsync(new Uri("/payment-instructions/reviews", UriKind.Relative), TestContext.Current.CancellationToken);
        var arrived = await handler.WaitForRequests(1, TestContext.Current.CancellationToken);
        handler.Release();
        using var response = await held;

        // Assert
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
        arrived.ShouldHaveSingleItem().Message.RequestUri!.AbsolutePath.ShouldBe("/payment-instructions/reviews");
        handler.Requests.ShouldHaveSingleItem();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public static async Task OnlyFirstMatch_holds_one_request_and_lets_later_ones_through()
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler { OnlyFirstMatch = true };
        using var client = new HttpClient(handler, disposeHandler: false);
        var first = client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);

        // Act
        using var second = await client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        var firstWasHeld = first.IsCompleted;
        handler.Release();
        using var firstResponse = await first;

        // Assert
        firstWasHeld.ShouldBeFalse();
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        firstResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public static async Task The_after_response_stage_lets_the_inner_handler_answer_before_it_holds_the_response()
    {
        // Arrange
        using var inner = new RecordingHttpMessageHandler();
        using var handler = new GatedHttpMessageHandler(inner) { Stage = GatedHttpStage.AfterResponse };
        using var client = new HttpClient(handler, disposeHandler: false);

        // Act
        var send = client.GetAsync(BaseAddress, TestContext.Current.CancellationToken);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);
        await Task.Run(async () =>
        {
            while (inner.Requests.Count == 0)
            {
                await Task.Yield();
            }
        }, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var innerSawRequestWhileHeld = inner.Requests.Count;
        var completedWhileHeld = send.IsCompleted;
        handler.Release();
        using var response = await send;

        // Assert
        innerSawRequestWhileHeld.ShouldBe(1);
        completedWhileHeld.ShouldBeFalse();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.PendingCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(GatedHttpStage.BeforeSend)]
    [InlineData(GatedHttpStage.AfterResponse)]
    public static async Task Cancelled_completes_when_the_token_of_a_held_request_fires(GatedHttpStage stage)
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler { Stage = stage };
        using var client = new HttpClient(handler, disposeHandler: false);
        using var cancellation = new CancellationTokenSource();
        var send = client.GetAsync(BaseAddress, cancellation.Token);
        await handler.WaitForRequests(1, TestContext.Current.CancellationToken);
        var cancelledBefore = handler.Cancelled.IsCompleted;

        // Act
        await cancellation.CancelAsync();
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>(async () => await send);
        await handler.Cancelled.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // Assert
        cancelledBefore.ShouldBeFalse();
        handler.PendingCount.ShouldBe(0);
    }

    [Fact]
    public static void The_synchronous_send_path_honours_the_match_the_stage_and_the_gate()
    {
        // Arrange
        using var handler = new GatedHttpMessageHandler { Stage = GatedHttpStage.AfterResponse, Match = request => request.Method == HttpMethod.Get };
        using var client = new HttpClient(handler, disposeHandler: false);
        handler.Release();
        using var gated = new HttpRequestMessage(HttpMethod.Get, BaseAddress);
        using var bypassed = new HttpRequestMessage(HttpMethod.Post, BaseAddress);

        // Act
        using var first = client.Send(gated, TestContext.Current.CancellationToken);
        using var second = client.Send(bypassed, TestContext.Current.CancellationToken);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        handler.Requests.ShouldHaveSingleItem();
    }
}
