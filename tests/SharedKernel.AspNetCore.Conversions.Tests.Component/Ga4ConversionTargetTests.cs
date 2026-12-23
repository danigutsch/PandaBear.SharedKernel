using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharedKernel.AspNetCore.Consent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Tests the Google Analytics 4 target: consent, the client id, limits, the secret and the payload.</summary>
public sealed class Ga4ConversionTargetTests
{
    private const string GaCookie = "_ga=GA1.1.123456789.1700000000";

    [Fact]
    public async Task An_event_with_analytics_consent_and_the_ga_cookie_is_sent_with_the_client_ID_and_denied_advertising_signals()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        var request = google.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Message.RequestUri!.GetLeftPart(UriPartial.Path).ShouldBe("https://www.google-analytics.com/mp/collect");
        request.Message.RequestUri.Query.ShouldContain("measurement_id=G-TEST123456", StringComparison.Ordinal);
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("client_id").GetString().ShouldBe("123456789.1700000000");
        body.RootElement.GetProperty("consent").GetProperty("ad_user_data").GetString().ShouldBe("DENIED");
        body.RootElement.GetProperty("consent").GetProperty("ad_personalization").GetString().ShouldBe("DENIED");
        var conversion = body.RootElement.GetProperty("events").EnumerateArray().ShouldHaveSingleItem();
        conversion.GetProperty("name").GetString().ShouldBe("purchase");
        conversion.GetProperty("params").GetProperty("event_id").GetString().ShouldBe("order-1");
        conversion.GetProperty("params").GetProperty("value").GetDecimal().ShouldBe(19.90m);
        conversion.GetProperty("params").GetProperty("currency").GetString().ShouldBe("EUR");
        conversion.GetProperty("timestamp_micros").GetInt64().ShouldBeGreaterThan(0);
        meters.Measurements.ShouldBeEmpty();
    }

    [Fact]
    public async Task Marketing_consent_grants_the_advertising_signals()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, ga4: true, meta: true);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics, ConsentCategory.Marketing], GaCookie);

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        var ga4 = google.Requests.ShouldHaveSingleItem(request => request.Message.RequestUri!.Host == "www.google-analytics.com");
        using var body = JsonDocument.Parse(ga4.Body!);
        body.RootElement.GetProperty("consent").GetProperty("ad_user_data").GetString().ShouldBe("GRANTED");
        body.RootElement.GetProperty("consent").GetProperty("ad_personalization").GetString().ShouldBe("GRANTED");
    }

    [Fact]
    public async Task An_event_without_analytics_consent_is_dropped_and_counted_without_a_request()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Marketing], GaCookie);

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        google.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBe(["ga4/no_consent=1"]);
    }

    [Fact]
    public async Task An_event_without_the_ga_cookie_is_dropped_and_counted_as_no_identifier()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], "_ga=garbage");

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        google.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBe(["ga4/no_identifier=1"]);
    }

    [Fact]
    public async Task More_than_25_events_of_one_browser_are_split_into_requests_of_at_most_25()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);
        var events = Enumerable.Range(0, 30).Select(index => ConversionHosts.Purchase($"order-{index}")).ToArray();

        // Act
        await ConversionHosts.Deliver(host, visitor, events);

        // Assert
        var counts = google.Requests.Select(request => JsonElement.Parse(request.Body!).GetProperty("events").GetArrayLength()).ToArray();
        counts.ShouldBe([25, 5]);
    }

    [Fact]
    public async Task Events_of_two_browsers_are_sent_in_separate_requests()
    {
        // Arrange
        using var google = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(google, meters, meta: false);
        var first = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie);
        var second = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], "_ga=GA1.1.111.222");
        var sender = host.Services.GetRequiredService<IConversionSender>();
        sender.Send(first, ConversionHosts.Purchase("a"));
        sender.Send(second, ConversionHosts.Purchase("b"));

        // Act
        await ConversionHosts.Deliver(host, first);

        // Assert
        var clients = google.Requests.Select(request => JsonElement.Parse(request.Body!).GetProperty("client_id").GetString()).ToArray();
        clients.ShouldBe(["123456789.1700000000", "111.222"]);
    }

    [Fact]
    public async Task A_rejected_or_failing_send_never_logs_the_secret()
    {
        // Arrange
        using var rejecting = new RecordingHttpMessageHandler(System.Net.HttpStatusCode.BadRequest);
        using var failing = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException(ConversionHosts.ApiSecret));
        using var logs = new RecordingLoggerProvider();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(rejecting, meters, logs: logs, meta: false);
        using var failingHost = ConversionHosts.Build(failing, meters, logs: logs, meta: false);

        // Act
        await ConversionHosts.Deliver(host, ConversionHosts.Visitor(host, [ConsentCategory.Analytics], GaCookie), ConversionHosts.Purchase());
        await ConversionHosts.Deliver(failingHost, ConversionHosts.Visitor(failingHost, [ConsentCategory.Analytics], GaCookie), ConversionHosts.Purchase());

        // Assert
        Measurements.Dropped(meters).ShouldBe(["ga4/rejected=1", "ga4/send_failed=1"]);
        logs.Records.ShouldContain(record => record.EventId.Id == ConversionTelemetry.SendRejectedEventId && record.Level == LogLevel.Warning);
        logs.Records.ShouldContain(record => record.EventId.Id == ConversionTelemetry.SendFailedEventId);
        logs.Records.ShouldAllSatisfy(record => record.Message.ShouldNotContain(ConversionHosts.ApiSecret, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("GA1.1.123.456", "123.456")]
    [InlineData("GA1.2.1.2", "1.2")]
    [InlineData("GA1.1.123", null)]
    [InlineData("GA1.1.abc.456", null)]
    [InlineData("GA1.1.123.456.789", null)]
    [InlineData("X1.1.123.456", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_client_ID_is_the_last_two_numbers_of_the_ga_cookie(string? cookie, string? expected)
    {
        // Act
        var clientId = Ga4ClientId.Of(cookie);

        // Assert
        clientId.ShouldBe(expected);
    }

    [Theory]
    [InlineData("MeasurementId=G-ABC;ApiSecret=")]
    [InlineData("MeasurementId=X-ABC;ApiSecret=hiddenvalue")]
    [InlineData("MeasurementId=G-abc;ApiSecret=hiddenvalue")]
    [InlineData("MeasurementId=G-ABC;ApiSecret=hidden value")]
    [InlineData("MeasurementId=G-ABC")]
    [InlineData("=;;=")]
    [InlineData("ApiSecret=hiddenvalue")]
    public void An_invalid_connection_string_stops_the_host_and_names_the_key_without_the_value(string connectionString)
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:ga4"] = connectionString;
        builder.AddConsent();
        builder.AddConversions().AddGa4();

        // Act
        Action start = () => builder.Build().StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();

        // Assert
        var failure = start.ShouldThrow<OptionsValidationException>();
        failure.Message.ShouldContain("ConnectionStrings:ga4", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("hidden", StringComparison.Ordinal);
    }

    [Fact]
    public void A_blank_connection_string_adds_no_target()
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:ga4"] = " ";
        builder.AddConsent();

        // Act
        builder.AddConversions().AddGa4();

        // Assert
        using var host = builder.Build();
        host.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldBeEmpty();
    }

    [Fact]
    public void The_target_is_declared_as_analytics_of_a_third_party_processor_only_when_its_setting_is_present()
    {
        // Arrange
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var google = new RecordingHttpMessageHandler();

        // Act
        using var present = ConversionHosts.Build(google, meters, meta: false);
        using var absent = ConversionHosts.Build(google, meters, ga4: false, meta: false);

        // Assert
        var declaration = present.Services.GetRequiredService<PrivacyCatalog>().Declarations.ShouldHaveSingleItem(d => d.Feature == Ga4PrivacyDeclaration.FeatureName);
        declaration.Category.ShouldBe(ConsentCategory.Analytics);
        declaration.RequiresConsent.ShouldBeTrue();
        declaration.Processor!.SelfHosted.ShouldBeFalse();
        declaration.Processor.Name.ShouldContain("Google", StringComparison.Ordinal);
        declaration.Cookies.ShouldBeEmpty();
        absent.Services.GetRequiredService<PrivacyCatalog>().Declarations.ShouldNotContain(d => d.Feature == Ga4PrivacyDeclaration.FeatureName);
    }

    [Fact]
    public void A_non_https_endpoint_is_refused_when_the_host_starts()
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:ga4"] = ConversionHosts.Ga4Connection;
        builder.AddConsent();
        builder.AddConversions().AddGa4(configure: options => options.Endpoint = new Uri("http://insecure.test/mp/collect"));

        // Act
        Action start = () => builder.Build().StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();

        // Assert
        var failure = start.ShouldThrow<OptionsValidationException>();
        failure.Message.ShouldContain("Endpoint", StringComparison.Ordinal);
    }
}
