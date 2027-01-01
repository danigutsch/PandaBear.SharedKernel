using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Builds the service containers that the tests of this project start from.</summary>
internal static class TestServices
{
    /// <summary>Builds the services that the static renderer needs.</summary>
    public static ServiceProvider ForStaticRendering() => new ServiceCollection()
        .AddLogging()
        .AddSingleton<IJSRuntime, UnusedJsRuntime>()
        .AddSingleton<NavigationManager, FixedNavigationManager>()
        .BuildServiceProvider();
}
