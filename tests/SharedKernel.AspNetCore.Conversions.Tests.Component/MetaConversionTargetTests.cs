using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Tests the Meta Conversions API target: payload, hashing, consent, deduplication and the token.</summary>
public sealed class MetaConversionTargetTests
{
    private const string TestEmailHash = "973dfe463ec85785f5f95af5ba3906eedb2d931c24e69824a89ea65dba4e813b";

    [Fact]
    public async Task A_conversion_with_marketing_consent_is_sent_as_a_server_event_with_the_visitor_data()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Marketing], "_fbp=fb.1.1558571054389.1098115397", "_fbc=fb.1.1554763741205.AbCdEf");
        var purchase = ConversionHosts.Purchase().WithEmail("  Test@Example.COM ").WithPhone("+1 (650) 555-1212");

        // Act
        await ConversionHosts.Deliver(host, visitor, purchase);

        // Assert
        var request = meta.Requests.ShouldHaveSingleItem();
        request.Message.RequestUri!.AbsoluteUri.ShouldBe("https://graph.facebook.com/v26.0/1234567890/events");
        using var body = JsonDocument.Parse(request.Body!);
        body.RootElement.GetProperty("access_token").GetString().ShouldBe(ConversionHosts.AccessToken);
        var sent = body.RootElement.GetProperty("data").EnumerateArray().ShouldHaveSingleItem();
        sent.GetProperty("event_name").GetString().ShouldBe("purchase");
        sent.GetProperty("event_id").GetString().ShouldBe("order-1");
        sent.GetProperty("action_source").GetString().ShouldBe("website");
        sent.GetProperty("event_source_url").GetString().ShouldBe("https://shop.test/checkout/done");
        sent.GetProperty("event_time").GetInt64().ShouldBe(purchase.Time.ToUnixTimeSeconds());
        sent.GetProperty("custom_data").GetProperty("value").GetDecimal().ShouldBe(19.90m);
        sent.GetProperty("custom_data").GetProperty("currency").GetString().ShouldBe("EUR");
        var user = sent.GetProperty("user_data");
        user.GetProperty("em").EnumerateArray().ShouldHaveSingleItem().GetString().ShouldBe(TestEmailHash);
        user.GetProperty("ph").EnumerateArray().ShouldHaveSingleItem().GetString().ShouldBe(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("16505551212"))));
        user.GetProperty("fbp").GetString().ShouldBe("fb.1.1558571054389.1098115397");
        user.GetProperty("fbc").GetString().ShouldBe("fb.1.1554763741205.AbCdEf");
        user.GetProperty("client_ip_address").GetString().ShouldBe("203.0.113.7");
        user.GetProperty("client_user_agent").GetString().ShouldBe("TestBrowser/1.0");
        meters.Measurements.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_token_travels_in_the_body_and_never_in_the_address_or_a_header()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);

        // Act
        await ConversionHosts.Deliver(host, ConversionHosts.Visitor(host, [ConsentCategory.Marketing], "_fbp=fb.1.1.2"), ConversionHosts.Purchase());

        // Assert
        var request = meta.Requests.ShouldHaveSingleItem();
        request.Message.RequestUri!.Query.ShouldBeEmpty();
        request.Message.Headers.ToString().ShouldNotContain(ConversionHosts.AccessToken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_marketing_consent_the_event_is_dropped_and_counted_never_sent_anonymised()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Analytics], "_fbp=fb.1.1.2");

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase().WithEmail("test@example.com"));

        // Assert
        meta.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBe(["meta/no_consent=1"]);
    }

    [Fact]
    public async Task A_visitor_that_sent_a_privacy_signal_without_deciding_is_dropped_as_no_consent()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Marketing]);
        visitor.Request.Headers.Cookie = string.Empty;
        visitor.Request.Headers["Sec-GPC"] = "1";

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        meta.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBe(["meta/no_consent=1"]);
    }

    [Fact]
    public async Task An_event_without_anything_to_match_on_is_dropped_as_no_identifier()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);
        var visitor = ConversionHosts.Visitor(host, [ConsentCategory.Marketing]);
        visitor.Request.Headers.UserAgent = string.Empty;

        // Act
        await ConversionHosts.Deliver(host, visitor, ConversionHosts.Purchase());

        // Assert
        meta.Requests.ShouldBeEmpty();
        Measurements.Dropped(meters).ShouldBe(["meta/no_identifier=1"]);
    }

    [Fact]
    public async Task An_event_without_value_has_no_custom_data_and_the_event_ID_round_trips_for_deduplication()
    {
        // Arrange
        using var meta = new RecordingHttpMessageHandler();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(meta, meters, ga4: false);
        var signUp = new ConversionEvent("sign_up", "pixel-event-77", new Uri("https://shop.test/welcome"), TimeProvider.System.GetUtcNow());

        // Act
        await ConversionHosts.Deliver(host, ConversionHosts.Visitor(host, [ConsentCategory.Marketing]), signUp);

        // Assert
        using var body = JsonDocument.Parse(meta.Requests.ShouldHaveSingleItem().Body!);
        var sent = body.RootElement.GetProperty("data").EnumerateArray().ShouldHaveSingleItem();
        sent.GetProperty("event_id").GetString().ShouldBe(signUp.EventId);
        sent.GetProperty("event_name").GetString().ShouldBe(signUp.Name);
        sent.TryGetProperty("custom_data", out _).ShouldBeFalse();
        sent.GetProperty("user_data").TryGetProperty("em", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_rejected_or_failing_send_never_logs_the_token()
    {
        // Arrange
        using var rejecting = new RecordingHttpMessageHandler(System.Net.HttpStatusCode.Unauthorized);
        using var failing = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException(ConversionHosts.AccessToken));
        using var logs = new RecordingLoggerProvider();
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var host = ConversionHosts.Build(rejecting, meters, logs: logs, ga4: false);
        using var failingHost = ConversionHosts.Build(failing, meters, logs: logs, ga4: false);

        // Act
        await ConversionHosts.Deliver(host, ConversionHosts.Visitor(host, [ConsentCategory.Marketing]), ConversionHosts.Purchase());
        await ConversionHosts.Deliver(failingHost, ConversionHosts.Visitor(failingHost, [ConsentCategory.Marketing]), ConversionHosts.Purchase());

        // Assert
        Measurements.Dropped(meters).ShouldBe(["meta/rejected=1", "meta/send_failed=1"]);
        logs.Records.ShouldAllSatisfy(record => record.Message.ShouldNotContain(ConversionHosts.AccessToken, StringComparison.Ordinal));
        logs.Records.ShouldContain(record => record.EventId.Id == ConversionTelemetry.SendRejectedEventId && record.Level == LogLevel.Warning);
    }

    [Theory]
    [InlineData("DatasetId=abc;AccessToken=hiddentoken")]
    [InlineData("DatasetId=1234567890;AccessToken=")]
    [InlineData("DatasetId=1234567890;AccessToken=hidden token")]
    [InlineData("DatasetId=1234567890")]
    [InlineData("=;;=")]
    public void An_invalid_connection_string_stops_the_host_and_names_the_key_without_the_value(string connectionString)
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:meta"] = connectionString;
        builder.AddConsent();
        builder.AddConversions().AddMeta();

        // Act
        Action start = () => builder.Build().StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();

        // Assert
        var failure = start.ShouldThrow<OptionsValidationException>();
        failure.Message.ShouldContain("ConnectionStrings:meta", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("hidden", StringComparison.Ordinal);
    }

    [Fact]
    public void An_invalid_API_version_is_refused()
    {
        // Arrange
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["ConnectionStrings:meta"] = ConversionHosts.MetaConnection;
        builder.AddConsent();
        builder.AddConversions().AddMeta(configure: options => options.GraphApiVersion = "latest");

        // Act
        Action start = () => builder.Build().StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();

        // Assert
        start.ShouldThrow<OptionsValidationException>().Message.ShouldContain("GraphApiVersion", StringComparison.Ordinal);
    }

    [Fact]
    public void The_target_is_declared_as_marketing_of_a_third_party_processor_only_when_its_setting_is_present()
    {
        // Arrange
        using var meters = new MeterCollector(ConversionTelemetry.MeterName);
        using var handler = new RecordingHttpMessageHandler();

        // Act
        using var present = ConversionHosts.Build(handler, meters, ga4: false);
        using var absent = ConversionHosts.Build(handler, meters, ga4: false, meta: false);

        // Assert
        var declaration = present.Services.GetRequiredService<PrivacyCatalog>().Declarations.ShouldHaveSingleItem(d => d.Feature == MetaPrivacyDeclaration.FeatureName);
        declaration.Category.ShouldBe(ConsentCategory.Marketing);
        declaration.RequiresConsent.ShouldBeTrue();
        declaration.Processor!.SelfHosted.ShouldBeFalse();
        declaration.Processor.Name.ShouldContain("Meta", StringComparison.Ordinal);
        absent.Services.GetRequiredService<PrivacyCatalog>().Declarations.ShouldNotContain(d => d.Feature == MetaPrivacyDeclaration.FeatureName);
        absent.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldBeEmpty();
    }
}
