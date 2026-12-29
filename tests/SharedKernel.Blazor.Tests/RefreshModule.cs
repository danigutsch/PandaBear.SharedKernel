using Microsoft.JSInterop;

namespace SharedKernel.Blazor.Tests;

/// <summary>The script of the island as <see cref="RefreshBrowser"/> gives it to the island.</summary>
/// <param name="browser">The browser.</param>
internal sealed class RefreshModule(RefreshBrowser browser) : IJSObjectReference
{
    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
        ValueTask.FromResult((TValue)(object)browser.Refresh(identifier, args));

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        ValueTask.FromResult((TValue)(object)browser.Refresh(identifier, args));

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        browser.Release();
        return ValueTask.CompletedTask;
    }
}
