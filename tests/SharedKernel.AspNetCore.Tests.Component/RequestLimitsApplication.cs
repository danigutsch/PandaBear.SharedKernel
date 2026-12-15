using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Starts a Kestrel host with the API request limits and one endpoint whose request timeout is 100 milliseconds.</summary>
internal static class RequestLimitsApplication
{
    /// <summary>Starts the host on a free loopback port.</summary>
    /// <param name="configure">Optional changes to the request limits.</param>
    /// <returns>The started host.</returns>
    public static async Task<WebApplication> Start(Action<ApiRequestLimitsOptions>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.WebHost.ConfigureApiRequestLimits(configure);
        builder.Services.AddMultipartUploadTimeout(TimeSpan.FromMinutes(2));

        var app = builder.Build();
        app.UseApiRequestTimeouts();
        app.MapGet("/slow", static async context => await Task.Delay(Timeout.Infinite, context.RequestAborted))
            .WithRequestTimeout(TimeSpan.FromMilliseconds(100));
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}
