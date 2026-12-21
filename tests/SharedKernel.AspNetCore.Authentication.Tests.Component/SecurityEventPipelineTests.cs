using System.Net;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Tests the authentication events through the real JwtBearer handler.</summary>
public sealed class SecurityEventPipelineTests
{
    private const string BadToken = "not.a.jwt-secret-value";

    [Fact]
    public async Task Request_without_a_token_is_challenged_and_reported_as_missing_token()
    {
        // Arrange
        await using var pipeline = await SecurityEventPipeline.Started();

        // Act
        using var response = await pipeline.Get("/secure");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var measurement = pipeline.Meters.ShouldHaveReported("challenge", "missing_token");
        measurement.Tags[AuthenticationTelemetry.SchemeTag].ShouldBe("Bearer");
    }

    [Fact]
    public async Task Request_with_a_bad_token_reports_a_bounded_failure_and_never_the_token()
    {
        // Arrange
        await using var pipeline = await SecurityEventPipeline.Started();

        // Act
        using var response = await pipeline.Get("/secure", BadToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var failed = pipeline.Meters.Measurements.Where(static m => (string?)m.Tags[AuthenticationTelemetry.EventTag] == "authentication_failed").ToArray().ShouldHaveSingleItem();
        failed.Tags[AuthenticationTelemetry.ReasonTag].ShouldBeOneOf("malformed_token", "invalid_token", "authentication_error");
        pipeline.ShouldNeverHaveLogged(BadToken);
        pipeline.ShouldHaveLoggedNoException();
    }

    [Fact]
    public async Task Authenticated_request_failing_a_policy_is_reported_as_forbidden_through_the_real_handler()
    {
        // Arrange
        await using var pipeline = await SecurityEventPipeline.Started();
        var token = SecurityEventTestApp.CreateValidToken();

        // Act
        using var response = await pipeline.Get("/admin", token);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var measurement = pipeline.Meters.ShouldHaveReported("forbidden", "insufficient_permission");
        measurement.Tags[AuthenticationTelemetry.SchemeTag].ShouldBe("Bearer");
        pipeline.ShouldNeverHaveLogged(token);
    }
}
