namespace SharedKernel.Blazor;

/// <summary>The copy of a <see cref="ConfirmDialog"/> that is not part of one question, in English by default.</summary>
public sealed record ConfirmDialogTexts
{
    /// <summary>Gets the accessible name of the button in the corner that closes the dialog like the declining button.</summary>
    public string Close { get; init; } = "Close";
}
