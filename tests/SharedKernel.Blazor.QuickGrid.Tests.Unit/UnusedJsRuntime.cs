using Microsoft.JSInterop;

namespace SharedKernel.Blazor.QuickGrid.Tests.Unit;

/// <summary>Is the JavaScript runtime of a server-side render, which never runs script: every call completes with the default value.</summary>
internal sealed class UnusedJsRuntime : IJSRuntime
{
    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(default(TValue)!);

    /// <inheritdoc />
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        ValueTask.FromResult(default(TValue)!);
}
