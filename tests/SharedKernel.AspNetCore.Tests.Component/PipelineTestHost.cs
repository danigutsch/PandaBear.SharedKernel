using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>A loopback host whose pipeline a test builds, with a client that never follows redirects.</summary>
internal sealed class PipelineTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private PipelineTestHost(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    /// <summary>Gets a client for the host; it does not follow redirects.</summary>
    public HttpClient Client { get; }

    /// <summary>Builds and starts a host.</summary>
    /// <param name="configure">Adds the middleware and endpoints under test.</param>
    /// <returns>The started host.</returns>
    public static async Task<PipelineTestHost> Start(Action<WebApplication> configure) => await Start(static _ => { }, configure);

    /// <summary>Builds and starts a host with services.</summary>
    /// <param name="services">Adds the services under test.</param>
    /// <param name="configure">Adds the middleware and endpoints under test.</param>
    /// <returns>The started host.</returns>
    public static async Task<PipelineTestHost> Start(Action<IServiceCollection> services, Action<WebApplication> configure) =>
        await Start(environment: null, services, configure);

    /// <summary>Starts a host in a named environment.</summary>
    /// <param name="environment">The environment name; the default of the host when <see langword="null"/>.</param>
    /// <param name="services">Registers the services.</param>
    /// <param name="configure">Builds the pipeline.</param>
    /// <returns>The started host.</returns>
    public static async Task<PipelineTestHost> Start(string? environment, Action<IServiceCollection> services, Action<WebApplication> configure)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        services(builder.Services);
        var app = builder.Build();
        configure(app);
        await app.StartAsync();
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true }) { BaseAddress = new Uri(app.Urls.Single()) };
        return new PipelineTestHost(app, client);
    }

    /// <summary>Sends a request.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="configure">Changes the request before it is sent.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponseMessage> Send(HttpMethod method, string path, Action<HttpRequestMessage>? configure = null)
    {
        using var request = new HttpRequestMessage(method, path);
        configure?.Invoke(request);
        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
