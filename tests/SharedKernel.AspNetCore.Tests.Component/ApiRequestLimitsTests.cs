using System.Net;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the Kestrel limits and request timeout policy of <see cref="ApiRequestLimits"/>.</summary>
public sealed class ApiRequestLimitsTests
{
    [Fact]
    public async Task API_hosts_cap_the_request_body_and_bound_slow_transports_by_default()
    {
        // Arrange
        await using var app = await RequestLimitsApplication.Start();

        // Act
        var limits = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits;

        // Assert
        limits.MaxRequestBodySize.ShouldBe(8 * 1024 * 1024);
        var minimumRate = limits.MinRequestBodyDataRate.ShouldNotBeNull();
        minimumRate.BytesPerSecond.ShouldBe(1_024);
        minimumRate.GracePeriod.ShouldBe(TimeSpan.FromSeconds(5));
        limits.RequestHeadersTimeout.ShouldBe(TimeSpan.FromSeconds(30));
        limits.KeepAliveTimeout.ShouldBe(TimeSpan.FromSeconds(130));
    }

    [Fact]
    public async Task The_limits_can_be_changed()
    {
        // Arrange
        await using var app = await RequestLimitsApplication.Start(configure: options =>
        {
            options.MaxRequestBodyBytes = 1024;
            options.MinRequestBodyBytesPerSecond = 2_048;
            options.MinRequestBodyGracePeriod = TimeSpan.FromSeconds(7);
            options.RequestHeadersTimeout = TimeSpan.FromSeconds(11);
            options.KeepAliveTimeout = TimeSpan.FromSeconds(12);
        });

        // Act
        var limits = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits;

        // Assert
        limits.MaxRequestBodySize.ShouldBe(1024);
        limits.MinRequestBodyDataRate.ShouldNotBeNull().BytesPerSecond.ShouldBe(2_048);
        limits.MinRequestBodyDataRate.GracePeriod.ShouldBe(TimeSpan.FromSeconds(7));
        limits.RequestHeadersTimeout.ShouldBe(TimeSpan.FromSeconds(11));
        limits.KeepAliveTimeout.ShouldBe(TimeSpan.FromSeconds(12));
    }

    [Fact]
    public async Task Multipart_uploads_get_the_registered_deadline_policy()
    {
        // Arrange
        await using var app = await RequestLimitsApplication.Start();

        // Act
        var policies = app.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value.Policies;

        // Assert
        policies[ApiRequestLimits.MultipartUploadTimeoutPolicy].Timeout.ShouldBe(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task An_endpoint_that_exceeds_its_request_timeout_answers_gateway_timeout()
    {
        // Arrange
        await using var app = await RequestLimitsApplication.Start();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.GetAsync(new Uri("/slow", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.GatewayTimeout);
    }

    [Fact]
    public void Request_limits_require_their_targets()
    {
        // Arrange
        Action configureLimits = () => _ = ApiRequestLimits.ConfigureApiRequestLimits(null!);
        Action addTimeout = () => _ = ApiRequestLimits.AddMultipartUploadTimeout(null!, TimeSpan.FromMinutes(1));
        Action useTimeouts = () => _ = ApiRequestLimits.UseApiRequestTimeouts(null!);

        // Act
        var webHost = configureLimits.ShouldThrow<ArgumentNullException>();
        var services = addTimeout.ShouldThrow<ArgumentNullException>();
        var app = useTimeouts.ShouldThrow<ArgumentNullException>();

        // Assert
        webHost.ParamName.ShouldBe("webHost");
        services.ParamName.ShouldBe("services");
        app.ParamName.ShouldBe("app");
    }
}
