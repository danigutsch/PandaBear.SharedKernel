using Npgsql;

namespace SharedKernel.UmamiRetention;

/// <summary>
/// The tables and columns of Umami 3.4 that the job relies on. A database without one of them, or with a visit table that is not listed here,
/// is refused: the job would otherwise run into an unknown layout or leave personal data behind without saying so.
/// </summary>
internal static class UmamiLayout
{
    private const string Sql =
        """
        select c.relname::text, a.attname::text
        from pg_catalog.pg_class c
        join pg_catalog.pg_attribute a on a.attrelid = c.oid and a.attnum > 0 and not a.attisdropped
        join pg_catalog.pg_namespace n on n.oid = c.relnamespace
        where n.nspname = pg_catalog.current_schema() and c.relkind in ('r', 'p')
        """;

    private static readonly Dictionary<string, string[]> VisitTables = new(StringComparer.Ordinal)
    {
        ["website_event"] = ["event_id", "website_id", "session_id", "created_at", "url_path", "referrer_domain", "event_type"],
        ["session"] = ["session_id", "country", "device", "created_at"],
        ["event_data"] = ["website_event_id", "created_at"],
        ["session_data"] = ["session_id", "created_at"],
        ["session_link"] = ["created_at"],
        ["revenue"] = ["session_id", "created_at"],
        ["heatmap_event"] = ["created_at"],
        ["session_replay"] = ["website_id", "visit_id", "created_at"],
        ["session_replay_saved"] = ["website_id", "visit_id", "created_at"],
    };

    private static readonly string[] VisitColumns = ["session_id", "visit_id", "website_event_id"];

    /// <summary>Compares the first schema on the connection's search path with the supported layout.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="ct">Cancels the query.</param>
    /// <exception cref="UmamiRetentionException">A column is missing, or an unknown table holds rows about visits.</exception>
    public static async Task Check(NpgsqlConnection connection, CancellationToken ct)
    {
        var columns = new HashSet<(string Table, string Column)>();
        using (var command = new NpgsqlCommand(Sql, connection))
        using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        var missing = VisitTables
            .SelectMany(static table => table.Value.Select(column => (Table: table.Key, Column: column)))
            .Where(expected => !columns.Contains(expected))
            .Select(static expected => $"{expected.Table}.{expected.Column}")
            .ToArray();
        if (missing.Length > 0)
        {
            throw new UmamiRetentionException(
                $"The database does not have the supported Umami layout. Missing in the first schema of the search path: {string.Join(", ", missing)}. Nothing was changed.");
        }

        var unknown = columns
            .Where(static column => VisitColumns.Contains(column.Column, StringComparer.Ordinal) && !VisitTables.ContainsKey(column.Table))
            .Select(static column => column.Table)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (unknown.Length > 0)
        {
            throw new UmamiRetentionException(
                $"The database does not have the supported Umami layout. Unknown tables with rows about visits: {string.Join(", ", unknown)}. Nothing was changed.");
        }
    }
}
