using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Runs a web application with real JWT bearer authentication and telemetry, and a client that calls it.</summary>
internal sealed class SecurityEventPipeline : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private SecurityEventPipeline(MeterCollector meters, RecordingLogger<AuthenticationEventReporter> logger, WebApplication app, HttpClient client)
    {
        Meters = meters;
        Logger = logger;
        _app = app;
        _client = client;
    }

    /// <summary>The collector for the authentication meters.</summary>
    public MeterCollector Meters { get; }

    /// <summary>The logger that records the reporter output.</summary>
    public RecordingLogger<AuthenticationEventReporter> Logger { get; }

    /// <summary>Starts the application with its <c>/secure</c> and <c>/admin</c> endpoints and creates the client for it.</summary>
    public static async Task<SecurityEventPipeline> Started()
    {
        var meters = new MeterCollector(AuthenticationTelemetry.MeterName);
        var logger = new RecordingLogger<AuthenticationEventReporter>();
        var app = await SecurityEventTestApp.Start(meters, logger);
        var client = new HttpClient { BaseAddress = new Uri(app.Urls.ShouldHaveSingleItem()) };
        return new SecurityEventPipeline(meters, logger, app, client);
    }

    /// <summary>Requests a path, presenting <paramref name="bearerToken"/> when one is given.</summary>
    /// <param name="path">The request path, such as <c>/secure</c>.</param>
    /// <param name="bearerToken">The bearer credential, or <see langword="null" /> to send none.</param>
    public async Task<HttpResponseMessage> Get(string path, string? bearerToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (bearerToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Asserts that no log message carries <paramref name="secret"/>.</summary>
    /// <param name="secret">The value that must never be logged.</param>
    public void ShouldNeverHaveLogged(string secret)
    {
        foreach (var record in Logger.Records)
        {
            record.Message.ShouldNotContain(secret, "the token must never be logged");
        }
    }

    /// <summary>Asserts that no log record carries an exception object.</summary>
    public void ShouldHaveLoggedNoException()
    {
        foreach (var record in Logger.Records)
        {
            record.Exception.ShouldBeNull("the exception object must not be attached");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        Meters.Dispose();
    }
}
