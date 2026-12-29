using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests what a host with the service defaults refuses once the host has signalled that the application is stopping.</summary>
public sealed class RefusalWhileStoppingTests
{
    private const string RefusalKey = "ServiceDefaults:RefusalWhileStopping";

    [Fact]
    public async Task A_request_before_the_application_stops_is_answered_untouched()
    {
        // Arrange
        await using var application = await StoppingApplication.Start();
        using var client = application.App.GetTestClient();

        // Act
        using var negotiate = await client.PostAsync(new Uri(StoppingApplication.NegotiatePath, UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        var body = await negotiate.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        negotiate.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(StoppingApplication.Answer);
        negotiate.Headers.ConnectionClose.ShouldNotBe(true, "a running application keeps its connections");
        negotiate.Headers.CacheControl.ShouldBeNull();
    }

    [Fact]
    public async Task The_first_request_of_a_hub_connection_is_refused_once_the_application_is_stopping()
    {
        // Arrange
        await using var application = await StoppingApplication.Start();
        using var client = application.App.GetTestClient();
        application.SignalStopping();

        // Act
        using var negotiate = await client.PostAsync(new Uri(StoppingApplication.NegotiatePath, UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        var body = await negotiate.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        negotiate.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        negotiate.Headers.ConnectionClose.ShouldBe(true, "the client must not reuse a connection to a host that is leaving");
        negotiate.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue("a cache must never answer for a host that is leaving");
        body.ShouldBeEmpty();
        application.Reached.ShouldBe(0, "the refusal runs before the application's own middleware");
    }

    [Theory]
    [InlineData("GET", "Upgrade", "websocket")]
    [InlineData("GET", "Accept", "text/event-stream")]
    [InlineData("GET", "Accept", "application/json, Text/Event-Stream;q=0.9")]
    [InlineData("CONNECT", "X-Test", "none")]
    [InlineData("POST", "Upgrade", "websocket")]
    public async Task A_request_that_starts_a_long_lived_connection_is_refused_once_the_application_is_stopping(string method, string header, string value)
    {
        // Arrange
        await using var application = await StoppingApplication.Start();
        using var client = application.App.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(StoppingApplication.WorkPath, UriKind.Relative));
        request.Headers.TryAddWithoutValidation(header, value).ShouldBeTrue();
        application.SignalStopping();

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.ConnectionClose.ShouldBe(true);
        application.Reached.ShouldBe(0);
    }

    [Theory]
    [InlineData("GET", "Accept", "text/html")]
    [InlineData("POST", "Accept", "application/json")]
    public async Task An_ordinary_request_is_still_answered_while_the_application_is_stopping(string method, string header, string value)
    {
        // Arrange
        await using var application = await StoppingApplication.Start();
        using var client = application.App.GetTestClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(StoppingApplication.WorkPath, UriKind.Relative));
        request.Headers.TryAddWithoutValidation(header, value).ShouldBeTrue();
        application.SignalStopping();

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(StoppingApplication.Answer);
        response.Headers.ConnectionClose.ShouldNotBe(true, "the server closes its connections itself when it stops");
    }

    [Fact]
    public async Task Readiness_is_unhealthy_and_liveness_is_healthy_while_the_application_is_stopping()
    {
        // Arrange
        await using var application = await StoppingApplication.Start();
        using var client = application.App.GetTestClient();
        using var before = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        application.SignalStopping();

        // Act
        using var health = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        using var alive = await client.GetAsync(new Uri("/alive", UriKind.Relative), TestContext.Current.CancellationToken);
        var healthText = await health.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var aliveText = await alive.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        before.StatusCode.ShouldBe(HttpStatusCode.OK);
        health.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        healthText.ShouldBe("Unhealthy", "a load balancer must stop sending requests to a host that is leaving");
        alive.StatusCode.ShouldBe(HttpStatusCode.OK);
        aliveText.ShouldBe("Healthy", "a stopping process must not be restarted");
    }

    [Theory]
    [InlineData(StoppingApplication.WorkPath)]
    [InlineData("/health")]
    [InlineData("/alive")]
    [InlineData("/missing")]
    public async Task Every_request_is_refused_once_the_application_is_stopping_when_the_host_asks_for_it(string path)
    {
        // Arrange
        await using var application = await StoppingApplication.Start(static options => options.RefusalWhileStopping = StoppingRefusal.AllRequests);
        using var client = application.App.GetTestClient();
        using var before = await client.GetAsync(new Uri(StoppingApplication.WorkPath, UriKind.Relative), TestContext.Current.CancellationToken);
        application.SignalStopping();

        // Act
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        before.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.ConnectionClose.ShouldBe(true);
        application.Reached.ShouldBe(1, "only the request before the stop reaches the application");
    }

    [Fact]
    public async Task A_request_in_flight_when_the_application_starts_to_stop_completes()
    {
        // Arrange
        await using var application = await StoppingApplication.Start(static options => options.RefusalWhileStopping = StoppingRefusal.AllRequests);
        using var client = application.App.GetTestClient();
        var inFlight = client.GetAsync(new Uri(StoppingApplication.HeldPath, UriKind.Relative), TestContext.Current.CancellationToken);
        await application.HeldRequestEntered.WaitAsync(TestContext.Current.CancellationToken);
        application.SignalStopping();

        // Act
        application.ReleaseHeldRequest();
        using var response = await inFlight;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(StoppingApplication.Answer);
        response.Headers.ConnectionClose.ShouldNotBe(true);
    }

    [Fact]
    public async Task Nothing_is_refused_and_readiness_stays_healthy_when_the_refusal_is_off()
    {
        // Arrange
        await using var application = await StoppingApplication.Start(static options => options.RefusalWhileStopping = StoppingRefusal.None);
        using var client = application.App.GetTestClient();
        application.SignalStopping();

        // Act
        using var negotiate = await client.PostAsync(new Uri(StoppingApplication.NegotiatePath, UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        using var health = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        negotiate.StatusCode.ShouldBe(HttpStatusCode.OK);
        negotiate.Headers.ConnectionClose.ShouldNotBe(true);
        health.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("HTTP/2")]
    [InlineData("HTTP/3")]
    public async Task A_refusal_over_a_multiplexed_protocol_carries_no_connection_header(string protocol)
    {
        // Arrange
        await using var application = await StoppingApplication.Start(static options => options.RefusalWhileStopping = StoppingRefusal.AllRequests);
        application.SignalStopping();

        // Act
        var context = await application.App.GetTestServer().SendAsync(
            request =>
            {
                request.Request.Method = HttpMethods.Get;
                request.Request.Path = StoppingApplication.WorkPath;
                request.Request.Protocol = protocol;
            },
            TestContext.Current.CancellationToken);

        // Assert
        context.Response.StatusCode.ShouldBe(StatusCodes.Status503ServiceUnavailable);
        context.Response.Headers.Connection.Count.ShouldBe(0, "HTTP/2 and HTTP/3 forbid the header");
    }

    [Theory]
    [InlineData("AllRequests", HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData("allrequests", HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData("NewConnections", HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable)]
    [InlineData("None", HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(" ", HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable)]
    public async Task The_deployment_chooses_the_refusal_in_configuration(string configured, HttpStatusCode work, HttpStatusCode negotiate)
    {
        // Arrange
        await using var application = await StoppingApplication.Start(settings: new Dictionary<string, string?> { [RefusalKey] = configured });
        using var client = application.App.GetTestClient();
        application.SignalStopping();

        // Act
        using var worked = await client.GetAsync(new Uri(StoppingApplication.WorkPath, UriKind.Relative), TestContext.Current.CancellationToken);
        using var negotiated = await client.PostAsync(new Uri(StoppingApplication.NegotiatePath, UriKind.Relative), content: null, TestContext.Current.CancellationToken);

        // Assert
        worked.StatusCode.ShouldBe(work);
        negotiated.StatusCode.ShouldBe(negotiate);
    }

    [Theory]
    [InlineData("Everything")]
    [InlineData("7")]
    public void A_refusal_in_configuration_that_is_not_a_known_value_fails_the_start_naming_its_key(string configured)
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        builder.Configuration[RefusalKey] = configured;

        // Act
        Action add = () => builder.AddApplicationDefaults();

        // Assert
        add.ShouldThrow<InvalidOperationException>().Message.ShouldContain(RefusalKey, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_set_in_code_that_is_not_a_known_value_is_refused()
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();

        // Act
        Action add = () => builder.AddApplicationDefaults(static options => options.RefusalWhileStopping = (StoppingRefusal)7);

        // Assert
        add.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configure");
    }
}
