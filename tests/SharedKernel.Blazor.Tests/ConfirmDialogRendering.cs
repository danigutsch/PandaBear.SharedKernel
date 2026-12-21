namespace SharedKernel.Blazor.Tests;

/// <summary>Puts questions to a rendered confirmation dialog.</summary>
internal static class ConfirmDialogRendering
{
    /// <summary>Asks the delete question on the renderer's dispatcher, as a page does.</summary>
    /// <param name="cut">The rendered dialog.</param>
    /// <returns>A task that completes with the answer.</returns>
    public static async Task<bool> AskToDelete(this IRenderedComponent<ConfirmDialog> cut) =>
        await cut.InvokeAsync(async () => await cut.Instance.Ask(ConfirmDialogTestRequests.Delete()));
}
