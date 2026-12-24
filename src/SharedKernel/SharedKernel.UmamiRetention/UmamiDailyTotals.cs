namespace SharedKernel.UmamiRetention;

/// <summary>
/// Names where the anonymous daily totals live: a schema of their own, which Umami's migrations never read or change. Read them as
/// <c>sum(views)</c>, because a day can hold more than one row for the same combination.
/// </summary>
public static class UmamiDailyTotals
{
    /// <summary>The schema.</summary>
    public const string SchemaName = "umami_retention";

    /// <summary>The table in <see cref="SchemaName"/>.</summary>
    public const string TableName = "daily_total";
}
