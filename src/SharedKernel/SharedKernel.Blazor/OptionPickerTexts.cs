namespace SharedKernel.Blazor;

/// <summary>
/// The copy of an <see cref="OptionPicker{TKey, TOption}"/>, in English by default. Replace any of it with <c>with</c> or an object
/// initializer to localize the picker or to name what it picks. A format is a composite format; its placeholders are listed with it.
/// </summary>
public sealed record OptionPickerTexts
{
    /// <summary>Gets the announcement while a search runs.</summary>
    public string Searching { get; init; } = "Searching…";

    /// <summary>Gets the announcement of the options shown: <c>{0}</c> shown, <c>{1}</c> in all, <c>{2}</c> the query.</summary>
    public string ShownFormat { get; init; } = "{0} of {1} options";

    /// <summary>Gets the announcement of a search that finds nothing: <c>{0}</c> the query.</summary>
    public string NoMatchesFormat { get; init; } = "No options match.";

    /// <summary>Gets the hint under results that show only part of the matches.</summary>
    public string Truncated { get; init; } = "Enter more to narrow the results.";

    /// <summary>Gets the alert when the options cannot be loaded and the loader gave no copy of its own.</summary>
    public string LoadFailed { get; init; } = "The options could not be loaded.";

    /// <summary>Gets the label of a chosen option that is not among the results and has no label of its own.</summary>
    public string SelectedFallback { get; init; } = "Selected option";

    /// <summary>Gets the field message for a value that is not a key.</summary>
    public string InvalidSelection { get; init; } = "Select a valid option.";
}
