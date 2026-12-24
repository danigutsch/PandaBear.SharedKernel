namespace SharedKernel.UmamiRetention;

/// <summary>How long rows stay in Umami's database, and how small a group the totals may show.</summary>
public sealed class UmamiRetentionOptions
{
    /// <summary>The default of <see cref="MinimumVisitors"/>.</summary>
    public const int DefaultMinimumVisitors = 5;

    /// <summary>The default of <see cref="BatchRows"/>.</summary>
    public const int DefaultBatchRows = 10_000;

    /// <summary>Gets the period in whole months, at least 1. A day is processed when it lies before the day that is this many months ago, in UTC.</summary>
    public required int RowMonths { get; init; }

    /// <summary>
    /// Gets the least number of different visitors, at least 2, that a total of one day may describe. Visitors are counted by Umami's session
    /// id, so reloading a page does not make a group larger.
    /// </summary>
    public int MinimumVisitors { get; init; } = DefaultMinimumVisitors;

    /// <summary>
    /// Gets the number of rows, at least 1, after which a transaction takes no further page or row. A page is never split, because its
    /// groups would then be counted in parts, so one page of one day is the largest transaction.
    /// </summary>
    public int BatchRows { get; init; } = DefaultBatchRows;
}
