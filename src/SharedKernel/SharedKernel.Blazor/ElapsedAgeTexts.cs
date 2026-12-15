namespace SharedKernel.Blazor;

/// <summary>The copy of an <see cref="ElapsedAge"/>, in English by default. Replace any of it with <c>with</c> or an object initializer to localize it.</summary>
public sealed record ElapsedAgeTexts
{
    /// <summary>Gets the text of an age of a day or more: <c>{0}</c> days, <c>{1}</c> hours, <c>{2}</c> minutes.</summary>
    public string DaysFormat { get; init; } = "{0}d {1}h {2}m";

    /// <summary>Gets the text of an age of less than a day: <c>{0}</c> hours, <c>{1}</c> minutes.</summary>
    public string HoursFormat { get; init; } = "{0}h {1}m";

    /// <summary>Gets the text shown when the age cannot be told: no time, no observation time, or a time after the observation.</summary>
    public string Missing { get; init; } = "Unavailable";
}
