using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using SharedKernel.AspNetCore;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Starts a test host with the planned maintenance switch set to a value.</summary>
internal static class MaintenanceApplication
{
    /// <summary>Starts a host that maps a health, an alive and a work endpoint behind <c>UseHttpMaintenance</c>.</summary>
    /// <param name="maintenance">The configured switch, or <see langword="null"/> when absent.</param>
    /// <param name="browser">Whether the host serves a browser page.</param>
    /// <returns>The started host.</returns>
    public static async Task<WebApplication> Start(string? maintenance, bool browser)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        builder.Configuration[DefaultsApplication.OtlpEndpointKey] = string.Empty;
        builder.Configuration[HttpMaintenanceConfiguration.EnabledKey] = maintenance;
        builder.AddApplicationDefaults();
        var enabled = builder.AddHttpMaintenanceReadiness();

        var app = builder.Build();
        app.UseHttpMaintenance(enabled, browser);
        app.MapGet("/health", static () => "ready");
        app.MapGet("/alive", static () => "alive");
        app.MapGet("/work", static () => "working");
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}
