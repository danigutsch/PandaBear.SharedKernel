using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests the planned HTTP maintenance switch, readiness check and responses.</summary>
public sealed class HttpMaintenanceTests
{
    private const string PlannedMaintenanceCheck = "planned-maintenance";

    [Fact]
    public async Task An_API_host_in_maintenance_answers_application_requests_with_a_non_cacheable_problem()
    {
        // Arrange
        await using var app = await MaintenanceApplication.Start("true", browser: false);
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync(new Uri("/work", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/problem+json");
        body.ShouldContain("\"title\":\"Scheduled maintenance\"", StringComparison.Ordinal);
        body.ShouldNotContain("working", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_browser_host_in_maintenance_answers_application_requests_with_a_non_cacheable_page()
    {
        // Arrange
        await using var app = await MaintenanceApplication.Start("true", browser: true);
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync(new Uri("/work", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        var contentType = response.Content.Headers.ContentType.ShouldNotBeNull();
        contentType.MediaType.ShouldBe("text/html");
        contentType.CharSet.ShouldBe("utf-8");
        body.ShouldContain("<h1>Scheduled maintenance</h1>", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_host_in_maintenance_keeps_answering_its_health_endpoints_and_reports_readiness_unhealthy(bool browser)
    {
        // Arrange
        await using var app = await MaintenanceApplication.Start("true", browser);
        using var client = app.GetTestClient();

        // Act
        var readiness = await client.GetStringAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        var liveness = await client.GetStringAsync(new Uri("/alive", UriKind.Relative), TestContext.Current.CancellationToken);
        var report = await app.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(static registration => registration.Name == PlannedMaintenanceCheck, TestContext.Current.CancellationToken);

        // Assert
        readiness.ShouldBe("ready");
        liveness.ShouldBe("alive");
        report.Status.ShouldBe(HealthStatus.Unhealthy);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task A_host_outside_maintenance_serves_application_requests_and_has_no_maintenance_check(string? maintenance)
    {
        // Arrange
        await using var app = await MaintenanceApplication.Start(maintenance, browser: true);
        using var client = app.GetTestClient();

        // Act
        var body = await client.GetStringAsync(new Uri("/work", UriKind.Relative), TestContext.Current.CancellationToken);
        var registrations = app.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

        // Assert
        body.ShouldBe("working");
        registrations.ShouldNotContain(static registration => registration.Name == PlannedMaintenanceCheck);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    [InlineData("False", false)]
    public void The_switch_is_parsed_and_defaults_to_disabled(string? value, bool expected)
    {
        // Act
        var enabled = HttpMaintenanceConfiguration.IsEnabled(value);

        // Assert
        enabled.ShouldBe(expected);
    }

    [Fact]
    public void A_switch_that_is_not_a_boolean_fails_startup()
    {
        // Arrange
        Action parse = () => _ = HttpMaintenanceConfiguration.IsEnabled("maybe");

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(HttpMaintenanceConfiguration.EnabledKey, StringComparison.Ordinal);
    }

    [Fact]
    public void Maintenance_readiness_requires_a_builder()
    {
        // Arrange
        Action add = () => _ = HttpMaintenanceExtensions.AddHttpMaintenanceReadiness(null!);

        // Act
        var exception = add.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("builder");
    }

    [Fact]
    public void Maintenance_responses_require_a_host()
    {
        // Arrange
        WebApplication? app = null;
        Action use = () => app!.UseHttpMaintenance(enabled: true, browser: true);

        // Act
        var exception = use.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("app");
    }
}
