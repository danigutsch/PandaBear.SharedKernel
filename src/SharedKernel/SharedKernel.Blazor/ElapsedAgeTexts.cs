namespace SharedKernel.Blazor;

/// <summary>The copy of an <see cref="ElapsedAge"/>, in English by default. Replace any of it with <c>with</c> or an object initializer to localize it.</summary>
public sealed record ElapsedAgeTexts
{
    /// <summary>Gets the text of an age of a day or more: <c>{0}</c> days, <c>{1}</c> hours, <c>{2}</c> minutes.</summary>
    public string DaysFormat { get; init; } = "{0}d {1}h {2}m";

    /// <summary>Gets the text of an age of less than a day: <c>{0}</c> hours, <c>{1}</c> minutes.</summary>
    public string HoursFormat { get; init; } = "{0}h {1}m";

    /// <summary>Gets the relative text of an age of less than a minute.</summary>
    public string JustNow { get; init; } = "just now";

    /// <summary>Gets the relative text of an age of one minute.</summary>
    public string MinuteAgo { get; init; } = "1 minute ago";

    /// <summary>Gets the relative text of an age of two to 59 minutes: <c>{0}</c> minutes.</summary>
    public string MinutesAgoFormat { get; init; } = "{0} minutes ago";

    /// <summary>Gets the relative text of an age of one hour.</summary>
    public string HourAgo { get; init; } = "1 hour ago";

    /// <summary>Gets the relative text of an age of two to 23 hours: <c>{0}</c> hours.</summary>
    public string HoursAgoFormat { get; init; } = "{0} hours ago";

    /// <summary>Gets the relative text of an age of one day.</summary>
    public string DayAgo { get; init; } = "1 day ago";

    /// <summary>Gets the relative text of an age of two days or more: <c>{0}</c> days.</summary>
    public string DaysAgoFormat { get; init; } = "{0} days ago";

    /// <summary>Gets the text shown when the age cannot be told: no time, no observation time, or a time after the observation.</summary>
    public string Missing { get; init; } = "Unavailable";
}
