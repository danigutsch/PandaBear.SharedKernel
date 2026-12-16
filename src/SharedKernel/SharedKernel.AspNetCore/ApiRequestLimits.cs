using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore;

/// <summary>Request limits for API hosts that accept uploads: a body size backstop, transport timeouts and a multipart deadline.</summary>
public static class ApiRequestLimits
{
    /// <summary>The name of the deadline policy for intake, scanning and processing of a multipart upload.</summary>
    public const string MultipartUploadTimeoutPolicy = "multipart-upload";

    /// <summary>Sets the Kestrel body size backstop and transport timeouts.</summary>
    /// <param name="webHost">The web host builder.</param>
    /// <param name="configure">Changes the limits; the defaults are those of <see cref="ApiRequestLimitsOptions"/>.</param>
    /// <returns>The same web host builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="webHost"/> is <see langword="null"/>.</exception>
    public static IWebHostBuilder ConfigureApiRequestLimits(this IWebHostBuilder webHost, Action<ApiRequestLimitsOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(webHost);

        var limits = new ApiRequestLimitsOptions();
        configure?.Invoke(limits);
        return webHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = limits.MaxRequestBodyBytes;
            options.Limits.MinRequestBodyDataRate = new MinDataRate(limits.MinRequestBodyBytesPerSecond, limits.MinRequestBodyGracePeriod);
            options.Limits.RequestHeadersTimeout = limits.RequestHeadersTimeout;
            options.Limits.KeepAliveTimeout = limits.KeepAliveTimeout;
        });
    }

    /// <summary>Registers <see cref="MultipartUploadTimeoutPolicy"/> for the multipart upload endpoints.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="timeout">The deadline of one upload request.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddMultipartUploadTimeout(this IServiceCollection services, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddRequestTimeouts(options => options.AddPolicy(MultipartUploadTimeoutPolicy, timeout));
    }

    /// <summary>Enables request timeouts and forwards the multipart deadline to implicit form binding.</summary>
    /// <param name="app">The application's middleware pipeline.</param>
    /// <returns>The same application builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
    public static IApplicationBuilder UseApiRequestTimeouts(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseRequestTimeouts();
        return app.UseFormBindingDeadline();
    }
}
