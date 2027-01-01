using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Testing.AspNetCore;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests that a reset connection seen by a body read is recorded by the request lifetime probe.</summary>
[TestScope(TestScope.Component)]
public sealed class RequestLifetimeProbeResetTests
{
    [Fact]
    public async Task A_reset_connection_seen_by_a_body_read_is_observed_as_a_disconnect_without_waiting_for_the_request_token()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var probe = new RequestLifetimeProbe("/upload");
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IStartupFilter>(new ResettingBodyStartupFilter());
        RequestProbeStartupFilter.Register(builder.Services, probe);
        await using var app = builder.Build();
        app.MapPost("/upload", async (HttpContext context) =>
        {
            await context.Request.Body.ReadExactlyAsync(new byte[16], context.RequestAborted);
            return Microsoft.AspNetCore.Http.Results.Ok();
        });
        await app.StartAsync(ct);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };

        // Act
        using var response = await client.PostAsync(new Uri("/upload", UriKind.Relative), new ByteArrayContent([1, 2, 3]), ct);
        await probe.Finished.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // Assert
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.InternalServerError);
        probe.Aborted.IsCompleted.ShouldBeTrue("the reset is the first sign of the disconnect");
        probe.DisconnectObserved.ShouldBeTrue();
    }
}
