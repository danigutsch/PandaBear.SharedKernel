using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.ServiceDefaults;

/// <summary>Registers the health checks of the service defaults and what a web host refuses while it stops.</summary>
internal static class DefaultHealthChecks
{
    private const string SelfCheckName = "self";
    private const string StoppingCheckName = "stopping";

    /// <summary>
    /// Adds the liveness check and, unless <paramref name="refusal"/> is <see cref="StoppingRefusal.None"/>, the readiness check that
    /// is unhealthy while the host stops and the startup filter that refuses requests then.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <param name="refusal">What a web host refuses while it stops.</param>
    public static void Add(IServiceCollection services, StoppingRefusal refusal)
    {
        var health = services.AddHealthChecks().AddCheck(SelfCheckName, static () => HealthCheckResult.Healthy(), [ServiceDefaultsExtensions.LiveTag]);
        if (refusal == StoppingRefusal.None)
        {
            return;
        }

        health.Add(new HealthCheckRegistration(
            StoppingCheckName,
            static provider => new StoppingHealthCheck(provider.GetRequiredService<IHostApplicationLifetime>()),
            failureStatus: null,
            tags: null));
        services.AddSingleton<IStartupFilter>(provider =>
            new StoppingRefusalStartupFilter(provider.GetRequiredService<IHostApplicationLifetime>(), refusal));
    }

    /// <summary>Returns what is wrong with <paramref name="refusal"/>, or <see langword="null"/> when it is a defined value.</summary>
    /// <param name="refusal">What a web host refuses while it stops.</param>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    public static string? Problem(StoppingRefusal refusal) =>
        Enum.IsDefined(refusal) ? null : "The refusal while stopping must be a value of StoppingRefusal.";
}
