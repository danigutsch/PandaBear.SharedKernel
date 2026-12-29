using Microsoft.Playwright.Xunit.v3;
using SharedKernel.Testing.Playwright;

namespace SharedKernel.ServiceDefaults.Tests.Component.Browser;

/// <summary>
/// Tests that a host with the service defaults stops promptly while a browser still has an Interactive Server page open. The browser
/// reconnects the moment the stopping host closes its circuit, and a connection accepted then would keep the server from stopping
/// until the shutdown timeout.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class StopWithOpenInteractivePageTests : PageTest
{
    private static readonly TimeSpan Prompt = TimeSpan.FromSeconds(5);

    [ChromiumTheory]
    [InlineData(StoppingRefusal.NewConnections)]
    [InlineData(StoppingRefusal.AllRequests)]
    public async Task A_host_with_an_open_interactive_page_stops_without_waiting_for_its_shutdown_timeout(StoppingRefusal refusal)
    {
        // Arrange
        await using var host = await InteractiveStopHost.Start(refusal);
        await Page.GotoAsync(host.Page.AbsoluteUri);
        var button = Page.GetByRole(Microsoft.Playwright.AriaRole.Button);
        await button.ClickAsync();
        await Expect(button).ToHaveTextAsync("Clicks: 1");

        // Act
        var elapsed = await host.Stop();

        // Assert
        Page.IsClosed.ShouldBeFalse("the page stays open, as a visitor's does when a host is replaced");
        elapsed.ShouldBeLessThan(Prompt, $"the shutdown timeout is {InteractiveStopHost.ShutdownTimeout}; a stop that takes that long waited for a connection nothing closes");
    }
}
