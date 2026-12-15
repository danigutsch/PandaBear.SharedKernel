using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Builds the confirmation requests that the dialog tests ask.</summary>
internal static class ConfirmDialogTestRequests
{
    /// <summary>Creates a request that asks to delete a tour.</summary>
    /// <param name="destructive">Whether the confirm button is styled as destructive.</param>
    /// <param name="returnTo">The control that gets the focus back, or null.</param>
    /// <returns>The request.</returns>
    public static ConfirmDialogRequest Delete(bool destructive = false, ElementReference? returnTo = null) => new()
    {
        Message = "Delete the tour?",
        Title = "Delete tour",
        ConfirmText = "Delete",
        CancelText = "Keep",
        Destructive = destructive,
        ReturnFocusTo = returnTo,
    };
}
