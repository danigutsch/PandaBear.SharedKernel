namespace SharedKernel.Blazor;

/// <summary>
/// The copy of a <see cref="ChangedRecordNotice"/>, in English by default. Replace any of it with <c>with</c> or an object initializer
/// to localize the notice. Every format is a composite format whose <c>{0}</c> is the record name that the notice is given.
/// </summary>
public sealed record ChangedRecordNoticeTexts
{
    /// <summary>Gets the message before the link: <c>{0}</c> the record name.</summary>
    public string MessageFormat { get; init; } = "This {0} was changed after you opened it. Your changes are not saved.";

    /// <summary>Gets the text of the link that opens the current record in a new tab: <c>{0}</c> the record name.</summary>
    public string LinkFormat { get; init; } = "Open the current {0} in a new tab";

    /// <summary>Gets the text after the link, with its leading space: <c>{0}</c> the record name.</summary>
    public string AfterLinkFormat { get; init; } = " to make your changes there.";
}
