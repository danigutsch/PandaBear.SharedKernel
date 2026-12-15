namespace SharedKernel.Blazor;

/// <summary>
/// The copy of a <see cref="RepeatedCreateNotice"/>, in English by default. Replace any of it with <c>with</c> or an object initializer
/// to localize the notice. Every format is a composite format whose <c>{0}</c> is the record name that the notice is given.
/// </summary>
public sealed record RepeatedCreateNoticeTexts
{
    /// <summary>Gets the message when someone else changed the saved record: <c>{0}</c> the record name.</summary>
    public string ChangedByOthersFormat { get; init; } = "This {0} was changed by someone else after it was saved. Your latest changes are not saved.";

    /// <summary>Gets the message when an earlier version is saved and the form cannot save the changes: <c>{0}</c> the record name.</summary>
    public string EarlierVersionFormat { get; init; } = "An earlier version of this {0} was saved. Your latest changes are not saved.";

    /// <summary>Gets the message when an earlier version is saved and the next submit saves the changes: <c>{0}</c> the record name.</summary>
    public string EarlierVersionCanSaveFormat { get; init; } = "An earlier version of this {0} was saved. Your latest changes are not saved yet.";

    /// <summary>Gets the text of the link that opens the saved record in a new tab: <c>{0}</c> the record name.</summary>
    public string OpenInNewTabFormat { get; init; } = "Open the saved {0} in a new tab";

    /// <summary>Gets the text of the link that goes to the saved record in this tab: <c>{0}</c> the record name.</summary>
    public string GoToFormat { get; init; } = "Go to the saved {0}";
}
