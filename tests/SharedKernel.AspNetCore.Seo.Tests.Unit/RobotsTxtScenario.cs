using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace SharedKernel.AspNetCore.Seo.Tests.Unit;

/// <summary>A running test host that serves a robots.txt policy; it owns the host and its client.</summary>
internal sealed class RobotsTxtScenario : IAsyncDisposable
{
    private readonly WebApplication app;

    private RobotsTxtScenario(WebApplication app, HttpClient client)
    {
        this.app = app;
        Client = client;
    }

    /// <summary>Gets the client of the test host.</summary>
    public HttpClient Client { get; }

    /// <summary>Starts a test host that maps robots.txt with <paramref name="policy"/>.</summary>
    /// <param name="policy">The policy text the application owns.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<RobotsTxtScenario> Serving(string policy, CancellationToken ct)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.MapRobotsTxt(policy);
        await app.StartAsync(ct);
        return new RobotsTxtScenario(app, app.GetTestClient());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}
