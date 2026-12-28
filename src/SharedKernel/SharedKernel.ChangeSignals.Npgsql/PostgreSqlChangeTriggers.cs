using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>
/// Writes the SQL of the triggers that send a notice when the rows of a table change. A migration keeps the returned text
/// as a literal, so that a later version of this package never changes a migration that already ran.
/// </summary>
/// <remarks>
/// <para>
/// A table gets three statement-level <c>AFTER</c> triggers, one each for <c>INSERT</c>, <c>UPDATE</c> and <c>DELETE</c>,
/// and one function for each trigger. The names are the table name followed by <c>_insert_notify</c>,
/// <c>_update_notify</c> and <c>_delete_notify</c>. <c>TRUNCATE</c> sends nothing.
/// </para>
/// <para>
/// A notice carries a key and never row data. The payload is empty, which means every key of the channel, when the
/// table has no key column, the key is <c>NULL</c> or an empty text, the key is 8000 bytes or longer, or one statement
/// changed more distinct keys than the limit.
/// </para>
/// </remarks>
public static class PostgreSqlChangeTriggers
{
    /// <summary>The number of distinct keys of one statement above which a single notice without a key is sent.</summary>
    public const int DefaultMaxDistinctKeys = 100;

    private const int MaxIdentifierBytes = 63;
    private const int PayloadByteLimit = 8000;
    private const int NameHashBytes = 4;
    private const string BodyTag = "$change_signal$";
    private const string NewRows = "new_rows";
    private const string OldRows = "old_rows";

    private static readonly ChangeEvent[] Events =
    [
        new("insert", "INSERT", $"NEW TABLE AS {NewRows}", [NewRows]),
        new("update", "UPDATE", $"OLD TABLE AS {OldRows} NEW TABLE AS {NewRows}", [NewRows, OldRows]),
        new("delete", "DELETE", $"OLD TABLE AS {OldRows}", [OldRows]),
    ];

    /// <summary>
    /// Returns the SQL that creates or replaces the three notify functions and triggers of a table. It needs PostgreSQL 14
    /// or later and can run again.
    /// </summary>
    /// <param name="table">The table name as stored, such as <c>Runs</c>. It is always quoted.</param>
    /// <param name="channel">The channel to notify: an unquoted identifier without upper-case letters, at most 63 bytes.</param>
    /// <param name="keyColumn">
    /// The column whose value, cast to text, is the key of a notice, or <see langword="null"/> to send one notice without a
    /// key for a statement that changed rows. It is always quoted.
    /// </param>
    /// <param name="schema">The schema of the table and its functions, or <see langword="null"/> for the search path.</param>
    /// <param name="maxDistinctKeys">The number of distinct keys of one statement above which one notice without a key is sent.</param>
    /// <returns>The SQL text, with line feeds as line ends.</returns>
    /// <exception cref="ArgumentException">
    /// A name is blank, longer than 63 bytes or holds a character that cannot be written, or <paramref name="channel"/> is
    /// not an unquoted lower-case identifier.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDistinctKeys"/> is less than one.</exception>
    public static string CreateSql(
        string table,
        string channel,
        string? keyColumn = null,
        string? schema = null,
        int maxDistinctKeys = DefaultMaxDistinctKeys)
    {
        EnsureName(table, nameof(table));
        if (!ChangeChannelName.IsValid(channel))
        {
            throw new ArgumentException(
                "The channel must be an unquoted PostgreSQL identifier without upper-case letters, at most 63 bytes long.",
                nameof(channel));
        }

        if (keyColumn is not null)
        {
            EnsureName(keyColumn, nameof(keyColumn));
        }

        if (schema is not null)
        {
            EnsureName(schema, nameof(schema));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxDistinctKeys, 1);

        var sql = new StringBuilder();
        var qualifier = Qualifier(schema);
        var quotedTable = qualifier + Quote(table);
        foreach (var change in Events)
        {
            var name = ObjectName(table, change.Name);
            var function = qualifier + Quote(name);
            _ = sql.Append(CultureInfo.InvariantCulture, $"CREATE OR REPLACE FUNCTION {function}() RETURNS trigger LANGUAGE plpgsql AS {BodyTag}\n");
            if (keyColumn is null)
            {
                AppendUnkeyedBody(sql, channel, change);
            }
            else
            {
                AppendKeyedBody(sql, channel, Quote(keyColumn), maxDistinctKeys, change);
            }

            _ = sql
                .Append("    RETURN NULL;\nEND;\n")
                .Append(CultureInfo.InvariantCulture, $"{BodyTag};\n")
                .Append(CultureInfo.InvariantCulture, $"CREATE OR REPLACE TRIGGER {Quote(name)} AFTER {change.Statement} ON {quotedTable} ")
                .Append(CultureInfo.InvariantCulture, $"REFERENCING {change.Referencing} FOR EACH STATEMENT EXECUTE FUNCTION {function}();\n");
        }

        return sql.ToString();
    }

    /// <summary>
    /// Returns the SQL that drops the three triggers and functions that <see cref="CreateSql"/> creates for a table. It can
    /// run again, and it leaves the table and other triggers alone.
    /// </summary>
    /// <param name="table">The table name as stored, as given to <see cref="CreateSql"/>.</param>
    /// <param name="schema">The schema given to <see cref="CreateSql"/>, or <see langword="null"/> for the search path.</param>
    /// <returns>The SQL text, with line feeds as line ends.</returns>
    /// <exception cref="ArgumentException">A name is blank, longer than 63 bytes or holds a character that cannot be written.</exception>
    public static string DropSql(string table, string? schema = null)
    {
        EnsureName(table, nameof(table));
        if (schema is not null)
        {
            EnsureName(schema, nameof(schema));
        }

        var sql = new StringBuilder();
        var qualifier = Qualifier(schema);
        var quotedTable = qualifier + Quote(table);
        foreach (var change in Events)
        {
            _ = sql.Append(CultureInfo.InvariantCulture, $"DROP TRIGGER IF EXISTS {Quote(ObjectName(table, change.Name))} ON {quotedTable};\n");
        }

        foreach (var change in Events)
        {
            _ = sql.Append(CultureInfo.InvariantCulture, $"DROP FUNCTION IF EXISTS {qualifier}{Quote(ObjectName(table, change.Name))}();\n");
        }

        return sql.ToString();
    }

    private static void AppendUnkeyedBody(StringBuilder sql, string channel, ChangeEvent change) => _ = sql
        .Append("BEGIN\n")
        .Append(CultureInfo.InvariantCulture, $"    IF EXISTS (SELECT 1 FROM {change.Rows[0]}) THEN\n")
        .Append(CultureInfo.InvariantCulture, $"        PERFORM pg_catalog.pg_notify('{channel}', '');\n")
        .Append("    END IF;\n");

    private static void AppendKeyedBody(StringBuilder sql, string channel, string keyColumn, int maxDistinctKeys, ChangeEvent change)
    {
        var rows = string.Join(" UNION ALL ", change.Rows.Select(table => $"SELECT {keyColumn}::text AS change_key FROM {table}"));
        _ = sql
            .Append("DECLARE\n")
            .Append("    payloads text[];\n")
            .Append("BEGIN\n")
            .Append("    SELECT array_agg(payload) INTO payloads\n")
            .Append("    FROM (\n")
            .Append(CultureInfo.InvariantCulture, $"        SELECT DISTINCT CASE WHEN octet_length(change_key) < {PayloadByteLimit} THEN change_key ELSE '' END AS payload\n")
            .Append(CultureInfo.InvariantCulture, $"        FROM ({rows}) AS changed\n")
            .Append(CultureInfo.InvariantCulture, $"        LIMIT {maxDistinctKeys + 1L}\n")
            .Append("    ) AS distinct_payloads;\n")
            .Append("    IF payloads IS NULL THEN\n")
            .Append("        RETURN NULL;\n")
            .Append("    END IF;\n")
            .Append(CultureInfo.InvariantCulture, $"    IF cardinality(payloads) > {maxDistinctKeys} THEN\n")
            .Append(CultureInfo.InvariantCulture, $"        PERFORM pg_catalog.pg_notify('{channel}', '');\n")
            .Append("    ELSE\n")
            .Append(CultureInfo.InvariantCulture, $"        PERFORM pg_catalog.pg_notify('{channel}', payload) FROM unnest(payloads) AS payload;\n")
            .Append("    END IF;\n");
    }

    private static string ObjectName(string table, string eventName)
    {
        var suffix = $"_{eventName}_notify";
        if (Encoding.UTF8.GetByteCount(table) + suffix.Length <= MaxIdentifierBytes)
        {
            return table + suffix;
        }

        // WHY: PostgreSQL cuts a longer name at 63 bytes, which would give two long table names the same function.
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(table)).AsSpan(0, NameHashBytes));
        var budget = MaxIdentifierBytes - suffix.Length - hash.Length - 1;
        var length = 0;
        foreach (var rune in table.EnumerateRunes())
        {
            if (rune.Utf8SequenceLength > budget)
            {
                break;
            }

            budget -= rune.Utf8SequenceLength;
            length += rune.Utf16SequenceLength;
        }

        return $"{table[..length]}_{hash}{suffix}";
    }

    private static void EnsureName(string name, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameterName);
        if (name.Contains('\0', StringComparison.Ordinal)
            || name.Contains(BodyTag, StringComparison.Ordinal)
            || Encoding.UTF8.GetByteCount(name) > MaxIdentifierBytes)
        {
            throw new ArgumentException(
                $"The name must be at most {MaxIdentifierBytes} bytes long and must not hold a null character or the text {BodyTag}.",
                parameterName);
        }
    }

    private static string Qualifier(string? schema) => schema is null ? string.Empty : Quote(schema) + ".";

    private static string Quote(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private sealed record ChangeEvent(string Name, string Statement, string Referencing, string[] Rows);
}
