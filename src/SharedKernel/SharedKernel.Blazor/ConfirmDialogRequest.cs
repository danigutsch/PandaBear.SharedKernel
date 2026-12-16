using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor;

/// <summary>What a <see cref="ConfirmDialog"/> asks. The texts are caller-supplied, and the dialog shows them as text, never as markup.</summary>
public sealed record ConfirmDialogRequest
{
    /// <summary>Gets the question, such as what is lost or changed.</summary>
    public required string Message { get; init; }

    /// <summary>Gets the title of the dialog.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the text of the button that confirms. Name the action, such as "Delete tour", rather than "OK".</summary>
    public required string ConfirmText { get; init; }

    /// <summary>Gets the text of the button that declines.</summary>
    public required string CancelText { get; init; }

    /// <summary>
    /// Gets whether confirming destroys or discards something: the confirming button then has the <c>confirm-dialog__confirm--danger</c>
    /// class. Focus starts on the declining button either way.
    /// </summary>
    public bool Destructive { get; init; }

    /// <summary>
    /// Gets the control that took the user here, such as the button that was pressed, which takes focus again when the dialog closes.
    /// Capture it with <c>@ref</c>; without it, focus is left to the browser, which drops it to the page.
    /// </summary>
    public ElementReference? ReturnFocusTo { get; init; }
}
