using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Is the navigation manager of a server-side render at a fixed address, which never navigates.</summary>
internal sealed class FixedNavigationManager : NavigationManager
{
    /// <summary>Initializes the manager at a fixed address.</summary>
    public FixedNavigationManager() => Initialize("http://localhost/", "http://localhost/list");
}
