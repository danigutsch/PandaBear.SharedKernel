using Microsoft.JSInterop;

namespace SharedKernel.Blazor.Tests;

/// <summary>The JavaScript runtime of <see cref="RefreshBrowser"/>, which only imports the script of the island.</summary>
/// <param name="browser">The browser.</param>
internal sealed class RefreshScript(RefreshBrowser browser) : IJSRuntime
{
    /// <inheritdoc />
    public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => (TValue)await browser.Import(identifier, args);

    /// <inheritdoc />
    public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        (TValue)await browser.Import(identifier, args);
}
