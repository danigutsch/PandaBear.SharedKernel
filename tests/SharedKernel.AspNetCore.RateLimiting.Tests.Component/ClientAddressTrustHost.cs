using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Starts a host that configures trusted forwarded headers from settings and a rate limiter, without a server.</summary>
internal static class ClientAddressTrustHost
{
    /// <summary>The standard forwarded-headers configuration section.</summary>
    internal const string Section = "Security:ForwardedHeaders";

    /// <summary>The name of the policy that <see cref="RemoteIpPolicy"/> adds.</summary>
    internal const string PolicyName = "visitors";

    /// <summary>Settings that say nothing about proxies or direct connections.</summary>
    internal static IReadOnlyDictionary<string, string?> NoSettings { get; } = new Dictionary<string, string?>();

    /// <summary>Adds the SharedKernel remote-address fixed-window policy <see cref="PolicyName"/>.</summary>
    /// <param name="options">The rate limiter options.</param>
    internal static void RemoteIpPolicy(RateLimiterOptions options) =>
        options.AddRemoteIpFixedWindowPolicy(PolicyName, 10, TimeSpan.FromMinutes(1));

    /// <summary>Creates settings with one value in the forwarded-headers section.</summary>
    /// <param name="key">The key inside the section.</param>
    /// <param name="value">The value.</param>
    /// <returns>The settings.</returns>
    internal static IReadOnlyDictionary<string, string?> Setting(string key, string value) =>
        new Dictionary<string, string?> { [$"{Section}:{key}"] = value };

    /// <summary>Builds the host and starts it, which runs the startup validation.</summary>
    /// <param name="environment">The host environment name.</param>
    /// <param name="settings">The configuration values.</param>
    /// <param name="limiter">Adds the rate-limit policies; no rate limiter is registered when it is <see langword="null"/>.</param>
    /// <param name="arrange">Changes the builder before the host is built.</param>
    /// <param name="forwardedHeaders">Whether the host registers trusted forwarded headers from the settings.</param>
    /// <returns>A task that completes when the host started and stopped again.</returns>
    internal static async Task Start(
        string environment,
        IReadOnlyDictionary<string, string?> settings,
        Action<RateLimiterOptions>? limiter,
        Action<HostApplicationBuilder>? arrange = null,
        bool forwardedHeaders = true)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(settings);
        if (forwardedHeaders)
        {
            builder.AddConfiguredTrustedForwardedHeaders();
        }

        if (limiter is not null)
        {
            builder.Services.AddRateLimiter(limiter);
        }

        arrange?.Invoke(builder);
        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }
}
