using SharedKernel.Observability.Npgsql;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Named starting states of index and table evidence for the index-health recommendation tests; each is healthy, so a test states only what makes its case differ.</summary>
internal static class PostgreSqlIndexEvidenceScenarios
{
    /// <summary>Builds an index of a large table that nothing has read in a reliable two-week window.</summary>
    /// <returns>The evidence.</returns>
    public static PostgreSqlIndexEvidence IdleIndex() => new()
    {
        Kind = PostgreSqlIndexEvidenceKind.Index,
        SchemaName = "public",
        TableName = "catalog_items",
        StatisticsWindow = TimeSpan.FromDays(14),
        ScanCount = 0,
        TuplesRead = 0,
        TuplesFetched = 0,
        EstimatedRows = 20_000,
        IsProtected = false,
        IsUsable = true,
        IsSimple = true,
        StatisticsAreReliable = true,
    };

    /// <summary>Builds an index of a large table that is read often enough to be reviewed for modification.</summary>
    /// <returns>The evidence.</returns>
    public static PostgreSqlIndexEvidence ReadHeavyIndex() => IdleIndex() with
    {
        ScanCount = 100,
        TuplesRead = 200_000,
        TuplesFetched = 100,
    };

    /// <summary>Builds a large table that is scanned sequentially often enough to be reviewed for a new index.</summary>
    /// <returns>The evidence.</returns>
    public static PostgreSqlIndexEvidence SequentiallyScannedTable() => IdleIndex() with
    {
        Kind = PostgreSqlIndexEvidenceKind.Table,
        ScanCount = 1_000,
        TuplesRead = 200_000,
    };
}
