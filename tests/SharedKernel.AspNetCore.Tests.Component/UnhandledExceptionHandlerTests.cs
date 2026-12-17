using System.Net;
using System.Text.Json;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the opt-in unhandled-exception handler end to end through <c>UseExceptionHandler</c>.</summary>
public sealed class UnhandledExceptionHandlerTests
{
    private const string SensitiveMessage = "secret-connection-string password=hunter2";

    [Fact]
    public async Task Unhandled_exception_returns_problem_details_with_trace_ID_and_no_exception_text()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/orders/42", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        mediaType.ShouldBe("application/problem+json");
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("status").GetInt32().ShouldBe(500);
        var traceId = document.RootElement.GetProperty("traceId").GetString();
        traceId.ShouldNotBeNull().ShouldNotBe(string.Empty);
        body.ShouldNotContain(SensitiveMessage, "the exception message must never reach the response");
        body.ShouldNotContain("InvalidOperationException", "the exception type must never reach the response");
    }

    [Fact]
    public async Task Unhandled_exception_logs_one_stable_event_with_only_bounded_values()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/orders/42", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        var record = logger.Records.ShouldHaveSingleItem();
        record.EventId.Id.ShouldBe(AspNetCoreTelemetry.UnhandledExceptionEventId);
        record.Exception.ShouldBeNull("the exception object must not be attached to the log record");
        record.Message.ShouldNotContain(SensitiveMessage, "the exception message must never reach the log");
        record.Message.ShouldNotContain("/orders/42", "the raw path must not reach the log");
        var keys = record.State.Select(static pair => pair.Key).Where(static key => key != "{OriginalFormat}");
        keys.ShouldBeEquivalentTo("ErrorType", "RouteTemplate", "StatusCode", "TraceId");
        record.State.ShouldContain(new KeyValuePair<string, object?>("ErrorType", typeof(InvalidOperationException).FullName));
        record.State.ShouldContain(new KeyValuePair<string, object?>("RouteTemplate", "/orders/{id}"));
        record.State.ShouldContain(new KeyValuePair<string, object?>("StatusCode", 500));
    }

    [Fact]
    public async Task Unhandled_exception_increments_a_counter_with_only_bounded_tags()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/orders/42", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        var measurement = meters.Measurements.ShouldHaveSingleItem();
        measurement.Instrument.ShouldBe(AspNetCoreTelemetry.UnhandledExceptionsCounterName);
        measurement.Value.ShouldBe(1L);
        measurement.Tags.Keys.ShouldBeEquivalentTo(
            AspNetCoreTelemetry.ErrorTypeTag,
            AspNetCoreTelemetry.RouteTemplateTag,
            AspNetCoreTelemetry.HandledTag);
        measurement.Tags[AspNetCoreTelemetry.ErrorTypeTag].ShouldBe("System.InvalidOperationException");
        measurement.Tags[AspNetCoreTelemetry.RouteTemplateTag].ShouldBe("/orders/{id}");
        measurement.Tags[AspNetCoreTelemetry.HandledTag].ShouldBe(true);
    }

    [Fact]
    public void Reporter_called_outside_a_request_counts_the_exception_as_handled_with_an_unmatched_route()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        var reporter = new UnhandledExceptionReporter(logger, meters);

        // Act
        reporter.Report(new InvalidOperationException(SensitiveMessage), routeTemplate: null, statusCode: 0, traceId: "trace-1", handled: true);

        // Assert
        var measurement = meters.Measurements.ShouldHaveSingleItem();
        measurement.Tags[AspNetCoreTelemetry.RouteTemplateTag].ShouldBe(AspNetCoreTelemetry.UnmatchedRoute);
        measurement.Tags[AspNetCoreTelemetry.HandledTag].ShouldBe(true);
        logger.Records.ShouldHaveSingleItem().Message.ShouldNotContain(SensitiveMessage, "the exception message must never reach the log");
    }

    [Fact]
    public async Task Bad_HTTP_request_keeps_its_status_and_is_not_counted_as_an_unhandled_exception()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.PostAsync(new Uri("/upload", UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        body.ShouldNotContain(SensitiveMessage, "the exception message must never reach the response");
        meters.Measurements.ShouldBeEmpty("a client error is not an unhandled exception");
        logger.Records.ShouldBeEmpty("a client error is not logged as an unhandled exception");
    }

    [Fact]
    public async Task A_host_reshapes_the_client_error_body_with_its_own_problem_details_customization()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger, UnhandledExceptionTestApp.RetitleUnreadableRequests);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var clientError = await client.PostAsync(new Uri("/upload", UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        using var serverError = await client.GetAsync(new Uri("/orders/42", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        clientError.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        using var clientBody = JsonDocument.Parse(await clientError.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        clientBody.RootElement.GetProperty("status").GetInt32().ShouldBe(413);
        clientBody.RootElement.GetProperty("title").GetString().ShouldBe("The request could not be read.");
        clientBody.RootElement.TryGetProperty("type", out _).ShouldBeFalse("the host removed the type");
        clientBody.RootElement.TryGetProperty("traceId", out _).ShouldBeFalse("the host removed the trace identifier");
        serverError.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        using var serverBody = JsonDocument.Parse(await serverError.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        serverBody.RootElement.GetProperty("traceId").GetString().ShouldNotBeNull().ShouldNotBe(string.Empty);
        meters.Measurements.ShouldHaveSingleItem("only the server error is counted");
    }

    [Fact]
    public async Task A_client_that_accepts_only_HTML_still_receives_the_problem_body_with_the_same_status()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/orders/42", UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Accept", "text/html");

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("status").GetInt32().ShouldBe(500);
        document.RootElement.GetProperty("title").GetString().ShouldBe("An unexpected error occurred.");
        document.RootElement.GetProperty("traceId").GetString().ShouldNotBeNull().ShouldNotBe(string.Empty);
        body.ShouldNotContain(SensitiveMessage, "the exception message must never reach the response");
        meters.Measurements.ShouldHaveSingleItem("the exception is counted once");
    }

    [Fact]
    public async Task A_host_customization_also_shapes_the_body_of_a_client_that_accepts_only_HTML()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger, UnhandledExceptionTestApp.RetitleUnreadableRequests);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/upload", UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Accept", "text/html");

        // Act
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(413);
        body.RootElement.GetProperty("title").GetString().ShouldBe("The request could not be read.");
        body.RootElement.TryGetProperty("type", out _).ShouldBeFalse("the host removed the type");
        body.RootElement.TryGetProperty("traceId", out _).ShouldBeFalse("the host removed the trace identifier");
        meters.Measurements.ShouldBeEmpty("a client error is not counted as an unhandled exception");
    }

    [Fact]
    public async Task Client_abort_is_left_to_the_framework_and_not_counted()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        var handler = new UnhandledExceptionHandler(new UnhandledExceptionReporter(logger, meters));
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = aborted.Token };

        // Act
        var handled = await handler.TryHandleAsync(httpContext, new OperationCanceledException(), TestContext.Current.CancellationToken);

        // Assert
        handled.ShouldBeFalse("the framework answers an aborted request");
        meters.Measurements.ShouldBeEmpty("an aborted request is not an unhandled exception");
    }

    [Fact]
    public async Task A_connection_reset_while_reading_the_body_is_left_to_the_framework_and_not_counted()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        var handler = new UnhandledExceptionHandler(new UnhandledExceptionReporter(logger, meters));
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        var reset = new Microsoft.AspNetCore.Connections.ConnectionResetException("The client closed the connection.");

        // Act
        var handled = await handler.TryHandleAsync(httpContext, reset, TestContext.Current.CancellationToken);
        var wrapped = await handler.TryHandleAsync(httpContext, new IOException("The request body could not be read.", reset), TestContext.Current.CancellationToken);

        // Assert
        handled.ShouldBeFalse("a client that reset the connection is not a server fault, even before the request token fires");
        wrapped.ShouldBeFalse("the reset is recognised inside an I/O exception");
        meters.Measurements.ShouldBeEmpty("a reset connection is not an unhandled exception");
        logger.Records.ShouldBeEmpty("a reset connection is not logged as an unhandled exception");
    }

    [Fact]
    public void Exception_after_the_response_started_can_be_reported_explicitly_as_not_handled()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var reporter = new UnhandledExceptionReporter(new RecordingLogger<UnhandledExceptionReporter>(), meters);
        var httpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext();

        // Act
        reporter.Report(httpContext, new InvalidOperationException(SensitiveMessage), handled: false);

        // Assert
        var measurement = meters.Measurements.ShouldHaveSingleItem();
        measurement.Tags[AspNetCoreTelemetry.HandledTag].ShouldBe(false);
        measurement.Tags[AspNetCoreTelemetry.RouteTemplateTag].ShouldBe(AspNetCoreTelemetry.UnmatchedRoute);
    }

    [Theory]
    [InlineData("/orders/{id}?token=abc", "/orders/{id}")]
    [InlineData("/orders/{id:int}#frag", "/orders/{id:int}")]
    [InlineData("https://example.test/orders/42", AspNetCoreTelemetry.UnmatchedRoute)]
    [InlineData("mailto:someone@example.test", AspNetCoreTelemetry.UnmatchedRoute)]
    [InlineData("  ", AspNetCoreTelemetry.UnmatchedRoute)]
    [InlineData("?token=abc", AspNetCoreTelemetry.UnmatchedRoute)]
    public void Route_template_is_normalized_defensively(string input, string expected)
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var reporter = new UnhandledExceptionReporter(new RecordingLogger<UnhandledExceptionReporter>(), meters);

        // Act
        reporter.Report(new InvalidOperationException(), input, 500, "trace", handled: true);

        // Assert
        meters.Measurements.ShouldHaveSingleItem().Tags[AspNetCoreTelemetry.RouteTemplateTag].ShouldBe(expected);
    }

    [Fact]
    public void Aggregate_and_reflection_wrappers_report_the_inner_exception_type()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var reporter = new UnhandledExceptionReporter(new RecordingLogger<UnhandledExceptionReporter>(), meters);

        // Act
        reporter.Report(new AggregateException(new InvalidOperationException()), "/a", 500, "t", handled: true);
        reporter.Report(new System.Reflection.TargetInvocationException(new ArgumentException()), "/a", 500, "t", handled: true);
        reporter.Report(new TimeoutException(), "/a", 500, "t", handled: true);

        // Assert
        meters.Measurements.Select(static m => m.Tags[AspNetCoreTelemetry.ErrorTypeTag])
            .ShouldBeEquivalentTo("System.InvalidOperationException", "System.ArgumentException", "System.TimeoutException");
    }

    [Fact]
    public async Task A_host_customization_keeps_the_title_of_a_problem_that_an_endpoint_wrote_itself()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger, UnhandledExceptionTestApp.RetitleUnreadableRequests);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/missing", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("title").GetString().ShouldBe("Not Found", "the customization must not reach a problem the handler did not write");
        body.RootElement.GetProperty("detail").GetString().ShouldBe("No such order.");
    }

    [Fact]
    public async Task A_customization_that_tests_only_the_status_retitles_every_client_problem_of_the_host()
    {
        // Arrange
        using var meters = new MeterCollector(AspNetCoreTelemetry.MeterName);
        var logger = new RecordingLogger<UnhandledExceptionReporter>();
        await using var app = await UnhandledExceptionTestApp.Start(meters, logger, options => options.CustomizeProblemDetails = context =>
        {
            if (context.ProblemDetails.Status < 500)
            {
                context.ProblemDetails.Title = "The request could not be read.";
            }
        });
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/missing", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        body.RootElement.GetProperty("title").GetString().ShouldBe("The request could not be read.", "the status alone cannot tell the handler's problems from the endpoints' own");
    }
}
