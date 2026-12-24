namespace SharedKernel.UmamiRetention;

/// <summary>What one run did. It holds counts only.</summary>
/// <param name="Cutoff">The first day, in UTC, whose rows stay.</param>
/// <param name="RowsAggregated">The page views, link hits and pixel hits that the stored totals count.</param>
/// <param name="RowsDeleted">The rows deleted from every visit table together.</param>
/// <param name="CombinationsSuppressed">The combinations of a day with too few visitors for a total of their own.</param>
/// <param name="UndatedRowsDeleted">The part of <paramref name="RowsDeleted"/> without a date, which no total counts.</param>
public sealed record UmamiRetentionReport(
    DateOnly Cutoff,
    long RowsAggregated,
    long RowsDeleted,
    long CombinationsSuppressed,
    long UndatedRowsDeleted);
