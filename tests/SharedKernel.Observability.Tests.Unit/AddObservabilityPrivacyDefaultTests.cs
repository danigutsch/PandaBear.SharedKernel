using Microsoft.Extensions.Logging;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Tests that <see cref="ObservabilityBuilderExtensions.AddObservability{TBuilder}"/> applies the privacy baseline without a separate opt-in call.</summary>
[Trait(Testing.TestTraitNames.CategoryName, Testing.TestTraitValues.SecurityCategory)]
public sealed class AddObservabilityPrivacyDefaultTests
{
    [Fact]
    public void Configure_opentelemetry_alone_strips_log_messages_scopes_exceptions_and_sensitive_attributes()
    {
        // Arrange
        using var host = new PrivacyLogHost(builder => builder.AddObservability());
        using var logScope = host.Logger.BeginScope(new Dictionary<string, object?> { ["scoped"] = "private@example.test" });
        var log = LoggerMessage.Define<string, string>(LogLevel.Error, new EventId(1),
            "Operation for {Email} ended with {Outcome}");

        // Act
        log(host.Logger, "private@example.test", "failed", new InvalidOperationException("private@example.test"));

        // Assert
        var result = host.Records.ShouldHaveSingleItem();
        result.ShouldBeStripped();
        result.Attributes.ShouldNotContain(attribute => attribute.Key == "Email");
        result.ShouldHaveAttribute("Outcome", "failed");
    }

    [Fact]
    public void Configure_opentelemetry_alone_strips_sensitive_trace_tags()
    {
        // Arrange
        using var host = new PrivacyTraceHost(builder => builder.AddObservability(), "privacy-default");

        // Act
        using (var activity = host.Source.StartActivity("operation").ShouldNotBeNull())
        {
            activity.SetTag("email", "private@example.test");
            activity.SetTag("http.route", "/records/{id}");
        }

        // Assert
        var result = host.Exported.ShouldHaveSingleItem();
        result.TagObjects.ShouldNotContain(tag => tag.Key == "email");
        result.TagObjects.ShouldContain(tag => tag.Key == "http.route");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Host_private_attributes_are_removed_whichever_order_the_two_calls_run(bool configureFirst)
    {
        // Arrange
        using var host = new PrivacyLogHost(builder =>
        {
            if (configureFirst)
            {
                builder.AddObservability().AddTelemetryPrivacy(static name => name == "HostPrivate");
            }
            else
            {
                builder.AddTelemetryPrivacy(static name => name == "HostPrivate").AddObservability();
            }
        });
        var log = LoggerMessage.Define<string, string>(LogLevel.Information, new EventId(2),
            "Operation for {HostPrivate} ended with {Outcome}");

        // Act
        log(host.Logger, "private", "ok", null);

        // Assert
        var result = host.Records.ShouldHaveSingleItem();
        result.Attributes.ShouldNotContain(attribute => attribute.Key == "HostPrivate");
        result.ShouldHaveAttribute("Outcome", "ok");
    }
}
