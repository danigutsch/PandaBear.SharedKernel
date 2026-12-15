using Microsoft.Extensions.Hosting;
using SharedKernel.Observability;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Builds a host with the application defaults and the infrastructure telemetry for the host source <c>Acme.*</c>.</summary>
internal static class TelemetryHost
{
    /// <summary>Builds the host.</summary>
    /// <param name="arrange">Optional changes to the builder before it builds.</param>
    /// <returns>The built host.</returns>
    public static IHost Build(Action<HostApplicationBuilder>? arrange = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration[DefaultsApplication.OtlpEndpointKey] = string.Empty;
        builder.AddApplicationDefaults().AddInfrastructureTelemetry("Acme.*");
        arrange?.Invoke(builder);
        return builder.Build();
    }
}
