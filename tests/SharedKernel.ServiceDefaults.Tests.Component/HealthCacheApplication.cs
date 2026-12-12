using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Starts an application whose readiness endpoint runs one counting check on a manual clock.</summary>
internal static class HealthCacheApplication
{
    /// <summary>Starts the application.</summary>
    /// <param name="check">The check the readiness endpoint runs.</param>
    /// <param name="time">The clock of the host.</param>
    /// <param name="cache">The health cache duration, or <see langword="null"/> to leave the default.</param>
    /// <returns>The started application.</returns>
    internal static async Task<WebApplication> Start(CountingHealthCheck check, ManualTimeProvider time, TimeSpan? cache) =>
        await DefaultsApplication.Start(
            "Production",
            options => options.HealthCacheDuration = cache ?? options.HealthCacheDuration,
            builder =>
            {
                builder.Services.AddSingleton<TimeProvider>(time);
                builder.Services.AddHealthChecks().AddCheck("dependency", check);
            });
}
