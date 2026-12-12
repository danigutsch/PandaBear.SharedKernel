using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Sends health probes to an in-memory application as if they arrived on a given listener.</summary>
internal static class HealthProbe
{
    /// <summary>Sends a GET request that arrived on the given local port.</summary>
    /// <param name="app">The started application.</param>
    /// <param name="path">The request path.</param>
    /// <param name="localPort">The port of the listener the request arrived on.</param>
    /// <param name="host">The value of the Host header.</param>
    /// <returns>The response status code.</returns>
    internal static async Task<HttpStatusCode> Get(WebApplication app, string path, int localPort, string host = "localhost")
    {
        var context = await app.GetTestServer().SendAsync(
            request =>
            {
                request.Request.Method = HttpMethods.Get;
                request.Request.Path = path;
                request.Request.Host = new HostString(host);
                request.Connection.LocalPort = localPort;
            },
            TestContext.Current.CancellationToken);
        return (HttpStatusCode)context.Response.StatusCode;
    }
}
