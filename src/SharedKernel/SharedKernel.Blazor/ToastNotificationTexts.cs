namespace SharedKernel.Blazor;

/// <summary>
/// The copy of a <see cref="ToastNotification"/>, in English by default. Replace any of it with <c>with</c> or an object initializer to
/// localize the toasts.
/// </summary>
public sealed record ToastNotificationTexts
{
    /// <summary>Gets the title of a success toast.</summary>
    public string SuccessTitle { get; init; } = "Success";

    /// <summary>Gets the title of an error toast.</summary>
    public string ErrorTitle { get; init; } = "Error";

    /// <summary>Gets the title of a warning toast.</summary>
    public string WarningTitle { get; init; } = "Warning";

    /// <summary>Gets the title of an information toast.</summary>
    public string InfoTitle { get; init; } = "Info";

    /// <summary>Gets the accessible name of the button that closes a toast.</summary>
    public string Close { get; init; } = "Close";
}
