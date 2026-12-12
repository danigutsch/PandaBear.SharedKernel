using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Builds a web host that requires explicit allowed hosts and exposes the host filter it would start with.</summary>
internal sealed class ExplicitAllowedHostsHost : IAsyncDisposable
{
    private readonly WebApplication _application;

    /// <summary>Builds the host for an environment; a <see langword="null"/> setting is left out of configuration.</summary>
    /// <param name="environment">The host environment name.</param>
    /// <param name="allowedHosts">The value of the allowed-hosts setting.</param>
    /// <param name="allowAnyHost">The value of the setting that accepts a filter allowing every host.</param>
    internal ExplicitAllowedHostsHost(string environment, string? allowedHosts, string? allowAnyHost = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.Sources.Clear();
        Dictionary<string, string?> settings = [];
        if (allowedHosts is not null)
        {
            settings[ExplicitAllowedHostsExtensions.AllowedHostsKey] = allowedHosts;
        }

        if (allowAnyHost is not null)
        {
            settings[ExplicitAllowedHostsExtensions.AllowAnyHostKey] = allowAnyHost;
        }

        builder.Configuration.AddInMemoryCollection(settings);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.RequireExplicitAllowedHosts();
        _application = builder.Build();
    }

    /// <summary>Reads the validated host names of the host filter, as the host filtering middleware does.</summary>
    /// <returns>The host names.</returns>
    internal IReadOnlyList<string> ReadAllowedHosts() =>
        [.. _application.Services.GetRequiredService<IOptions<HostFilteringOptions>>().Value.AllowedHosts];

    /// <summary>Starts the host, which runs the startup validation, and stops it again.</summary>
    /// <returns>A task that completes when the host started and stopped again.</returns>
    internal async Task Start()
    {
        await _application.StartAsync(TestContext.Current.CancellationToken);
        await _application.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _application.DisposeAsync();
}
