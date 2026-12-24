using System.Globalization;
using System.Text.RegularExpressions;

namespace SharedKernel.Privacy;

/// <summary>
/// How long data is kept: an exact length, such as 30 days, or a number of calendar months, such as 13 months or 5 years. A
/// <see cref="TimeSpan"/> converts implicitly to an exact length. A visitor reads the period in the unit it was stated in, except that
/// whole years are always read as years.
/// </summary>
/// <remarks>
/// 396 days and 13 months are different periods, so restating one as the other changes <see cref="PrivacyCatalog.Version"/> of a catalog
/// whose declaration states it.
/// </remarks>
public readonly partial record struct RetentionPeriod
{
    private const int MonthsPerYear = 12;

    private RetentionPeriod(TimeSpan duration, int months)
    {
        Duration = duration;
        Months = months;
    }

    /// <summary>Gets the exact length, or <see cref="TimeSpan.Zero"/> when the period is stated in calendar months.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Gets the number of calendar months, or 0 when the period has an exact length.</summary>
    public int Months { get; }

    /// <summary>Gets a value indicating whether the period is longer than nothing.</summary>
    public bool IsPositive => Months > 0 || Duration > TimeSpan.Zero;

    /// <summary>Makes a period of an exact length.</summary>
    /// <param name="duration">The length. The user of the period decides whether zero or less is valid; see <see cref="IsPositive"/>.</param>
    /// <returns>The period.</returns>
    public static RetentionPeriod FromTimeSpan(TimeSpan duration) => new(duration, 0);

    /// <summary>Makes a period of calendar months.</summary>
    /// <param name="months">The number of months, at least 1.</param>
    /// <returns>The period.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="months"/> is less than 1.</exception>
    public static RetentionPeriod FromMonths(int months)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(months, 1);

        return new RetentionPeriod(TimeSpan.Zero, months);
    }

    /// <summary>Makes a period of calendar years, which are 12 months each.</summary>
    /// <param name="years">The number of years, at least 1.</param>
    /// <returns>The period.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="years"/> is less than 1 or too large to count in months.</exception>
    public static RetentionPeriod FromYears(int years)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(years, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(years, int.MaxValue / MonthsPerYear);

        return new RetentionPeriod(TimeSpan.Zero, years * MonthsPerYear);
    }

    /// <summary>Makes a period of an exact length.</summary>
    /// <param name="duration">The length.</param>
    public static implicit operator RetentionPeriod(TimeSpan duration) => FromTimeSpan(duration);

    /// <summary>
    /// Reads a period from a setting: a time span such as <c>30.00:00:00</c> for 30 days, or an ISO 8601 number of months, years or both,
    /// such as <c>P13M</c>, <c>P5Y</c> or <c>P1Y6M</c>.
    /// </summary>
    /// <param name="text">The text, read without regard to the culture.</param>
    /// <param name="period">The period, or the default value when the text is none.</param>
    /// <returns><see langword="true"/> when the text is a period.</returns>
    public static bool TryParse(string? text, out RetentionPeriod period)
    {
        period = default;
        if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var duration))
        {
            period = duration;
            return true;
        }

        var match = CalendarPeriod().Match(text ?? string.Empty);
        var months = (Number(match.Groups["years"]) * MonthsPerYear) + Number(match.Groups["months"]);
        if (months == 0)
        {
            return false;
        }

        period = FromMonths(months);
        return true;
    }

    /// <summary>Writes the period in the form that <see cref="TryParse"/> reads, without regard to the culture.</summary>
    /// <returns>The period, such as <c>30.00:00:00</c> or <c>P13M</c>.</returns>
    public override string ToString() =>
        Months > 0 ? string.Create(CultureInfo.InvariantCulture, $"P{Months}M") : Duration.ToString("c", CultureInfo.InvariantCulture);

    private static int Number(Group digits) => digits.Success ? int.Parse(digits.ValueSpan, CultureInfo.InvariantCulture) : 0;

    [GeneratedRegex(@"\AP(?:(?<years>[0-9]{1,4})Y)?(?:(?<months>[0-9]{1,4})M)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CalendarPeriod();
}
