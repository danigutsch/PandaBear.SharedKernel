using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>
/// An in-memory web application with the service defaults that can be told to stop while it still answers: the host signals
/// <c>ApplicationStopping</c> and the test server keeps serving, as a real server does until the stopping callbacks have returned.
/// </summary>
internal sealed class StoppingApplication : IAsyncDisposable
{
    /// <summary>The path of an ordinary endpoint, which answers <see cref="Answer"/>.</summary>
    public const string WorkPath = "/work";

    /// <summary>The path of the first request of a SignalR connection to a hub at <c>/hub</c>.</summary>
    public const string NegotiatePath = "/hub/negotiate";

    /// <summary>The path of an endpoint that answers only after <see cref="ReleaseHeldRequest"/>.</summary>
    public const string HeldPath = "/held";

    /// <summary>What the endpoints answer.</summary>
    public const string Answer = "answered";

    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _reached;

    private StoppingApplication(WebApplication app) => App = app;

    /// <summary>Gets the started application.</summary>
    public WebApplication App { get; }

    /// <summary>Gets the number of requests that reached the application's own middleware.</summary>
    public int Reached => Volatile.Read(ref _reached);

    /// <summary>Gets a task that completes when a request to <see cref="HeldPath"/> is in its endpoint.</summary>
    public Task HeldRequestEntered => _entered.Task;

    /// <summary>Starts the application.</summary>
    /// <param name="configure">Changes the service defaults settings.</param>
    /// <param name="settings">Configuration values that are present before the service defaults are added.</param>
    /// <returns>The started application.</returns>
    public static async Task<StoppingApplication> Start(
        Action<ServiceDefaultsOptions>? configure = null,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        var app = DefaultsApplication.Build("Production", configure, settings: settings);
        var application = new StoppingApplication(app);
        app.Use(async (context, next) =>
        {
            Interlocked.Increment(ref application._reached);
            await next(context);
        });
        app.MapHealthEndpoints();
        app.MapMethods(WorkPath, [HttpMethods.Get, HttpMethods.Post, HttpMethods.Connect], static () => Answer);
        app.MapPost(NegotiatePath, static () => Answer);
        app.MapGet(HeldPath, async () =>
        {
            application._entered.SetResult();
            await application._release.Task;
            return Answer;
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        return application;
    }

    /// <summary>Signals that the application is stopping, as the host does before it stops the server.</summary>
    public void SignalStopping() => App.Lifetime.StopApplication();

    /// <summary>Lets the request to <see cref="HeldPath"/> finish.</summary>
    public void ReleaseHeldRequest() => _release.SetResult();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _release.TrySetResult();
        await App.DisposeAsync();
    }
}
