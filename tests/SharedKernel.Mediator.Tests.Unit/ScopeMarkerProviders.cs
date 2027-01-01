using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Builds the service providers of the scope initializer tests.</summary>
internal static class ScopeMarkerProviders
{
    /// <summary>Builds a provider with a scoped <see cref="ScopeMarker"/> and <see cref="MarkerSender"/>.</summary>
    /// <param name="log">The shared log.</param>
    /// <returns>The provider.</returns>
    public static ServiceProvider Create(ScopeLog log) =>
        new ServiceCollection()
            .AddSingleton(log)
            .AddScoped<ScopeMarker>()
            .AddScoped<ISender, MarkerSender>()
            .BuildServiceProvider();

    /// <summary>Opens the scope that the code which sends a request lives in, such as a circuit.</summary>
    /// <param name="provider">The application's services.</param>
    /// <returns>The scope, which the caller disposes.</returns>
    public static AsyncServiceScope OpenCallerScope(ServiceProvider provider) => provider.CreateAsyncScope();
}
