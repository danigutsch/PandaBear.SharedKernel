using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharedKernel.Testing.Playwright;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the order in which a browser test with an application of its own lets go of its pages and its application.</summary>
[TestScope(TestScope.System)]
public sealed class KestrelPageTestDisposalTests : OwnHostPageTest
{
    private bool[]? _pagesClosedWhenStopping;

    [ChromiumFact]
    public async Task The_pages_of_the_test_are_closed_before_its_application_stops()
    {
        // Arrange
        var second = await Context.NewPageAsync();
        Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping
            .Register(() => _pagesClosedWhenStopping = [Page.IsClosed, second.IsClosed]);

        // Act
        await Page.GotoAsync(new Uri(BaseUri, "ping").AbsoluteUri);

        // Assert
        Page.IsClosed.ShouldBeFalse("the page is open while the test runs; DisposeAsync checks what the application saw when it stopped");
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Chromium.IsInstalled)
        {
            _pagesClosedWhenStopping.ShouldNotBeNull("the application of the test stops when the test is disposed")
                .ShouldBe([true, true], "an open page reconnects to a stopping application and can keep it from stopping");
        }
    }
}
