using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests that <see cref="ObservabilityBuilderExtensions.AddTelemetryPrivacy{TBuilder}"/> wires both privacy processors ahead of host-added exporters.</summary>
[Trait(Testing.TestTraitNames.CategoryName, Testing.TestTraitValues.SecurityCategory)]
public sealed class TelemetryPrivacyRegistrationTests
{
    [Fact]
    public void Add_telemetry_privacy_returns_builder()
    {
        // Arrange
        var builder = new HostApplicationBuilder();

        // Act
        var result = builder.AddTelemetryPrivacy();

        // Assert
        result.ShouldBeSameAs(builder);
    }

    [Fact]
    public void Add_telemetry_privacy_strips_log_messages_scopes_exceptions_and_host_private_attributes()
    {
        // Arrange
        using var host = new PrivacyLogHost(builder => builder.AddObservability().AddTelemetryPrivacy(static name => name == "HostPrivate"));
        using var logScope = host.Logger.BeginScope(new Dictionary<string, object?> { ["scoped"] = "private@example.test" });
        var log = LoggerMessage.Define<string, string>(LogLevel.Error, new EventId(1),
            "Operation for {HostPrivate} ended with {Outcome}");

        // Act
        log(host.Logger, "private@example.test", "failed", new InvalidOperationException("private@example.test"));

        // Assert
        var result = host.Records.ShouldHaveSingleItem();
        result.ShouldBeStripped();
        result.Attributes.ShouldNotContain(attribute => attribute.Key == "HostPrivate");
        result.ShouldHaveAttribute("Outcome", "failed");
    }

    [Fact]
    public void Add_telemetry_privacy_strips_sensitive_trace_tags_and_host_private_tags()
    {
        // Arrange
        using var host = new PrivacyTraceHost(builder => builder.AddTelemetryPrivacy(static name => name == "host.private"), "privacy-registration");

        // Act
        using (var activity = host.Source.StartActivity("operation").ShouldNotBeNull())
        {
            activity.SetTag("email", "private@example.test");
            activity.SetTag("host.private", "private");
            activity.SetTag("http.route", "/records/{id}");
        }

        // Assert
        var result = host.Exported.ShouldHaveSingleItem();
        result.TagObjects.ShouldNotContain(tag => tag.Key is "email" or "host.private");
        result.TagObjects.ShouldContain(tag => tag.Key == "http.route");
    }
}
