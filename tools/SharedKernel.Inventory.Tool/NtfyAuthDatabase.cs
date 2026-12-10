using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads a restored ntfy auth database without ever changing it. The file is opened read-only and immutable, so SQLite creates no <c>-wal</c> or <c>-shm</c> file beside it and never
/// recovers a journal. A write-ahead log that sits beside the file is a failure of its own: the main file alone would be stale, and that is the failure this check exists for.
/// Every statement is a fixed string; a table or column name never comes from the file.
/// </summary>
internal static class NtfyAuthDatabase
{
    private const long MaximumBytes = 256L * 1024 * 1024;
    private const int MaximumRows = 100_000;
    private static readonly string[] RequiredTables = ["user", "user_access"];

    /// <summary>Opens the restored database and reads the users and the read grants.</summary>
    /// <param name="path">The restored <c>auth.db</c>.</param>
    /// <param name="initialise">Loads the SQLite native library; tests replace it to prove the failure when the library is missing.</param>
    internal static NtfyAuthRead Read(string path, Action? initialise = null)
    {
        var refusal = Refuse(path);
        if (refusal is not null)
        {
            return NtfyAuthRead.Refused(refusal);
        }

        try
        {
            (initialise ?? SQLitePCL.Batteries_V2.Init)();
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = new Uri(Path.GetFullPath(path)).AbsoluteUri + "?mode=ro&immutable=1", Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            using (connection)
            {
                connection.Open();
                return Inspect(connection);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return NtfyAuthRead.Refused("the SQLite native library (libe_sqlite3 / e_sqlite3.dll / libe_sqlite3.dylib) could not be loaded; it must sit beside the executable");
        }
        catch (SqliteException ex)
        {
            return NtfyAuthRead.Refused($"sqlite cannot read it (error {ex.SqliteErrorCode.ToString(CultureInfo.InvariantCulture)}) - restored bytes, no database");
        }
    }

    private static string? Refuse(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            return "no such file - the restore produced nothing (a --include or --tag matching no snapshot path exits 0)";
        }

        if (file.LinkTarget is not null || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return "is a symbolic link, which a restore is not followed through";
        }

        if (file.Length == 0)
        {
            return "zero bytes - the file came back, the database did not";
        }

        if (file.Length > MaximumBytes)
        {
            return "is larger than 256 MiB, which no ntfy auth database is";
        }

        return new FileInfo(path + "-wal") is { Exists: true, Length: > 0 }
            ? "a non-empty write-ahead log sits beside the file - the main file alone is stale (committed changes may be missing from it), so the restore is not proven"
            : null;
    }

    private static NtfyAuthRead Inspect(SqliteConnection connection)
    {
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "PRAGMA integrity_check";
            if (check.ExecuteScalar() is not "ok")
            {
                return NtfyAuthRead.Refused("sqlite integrity_check does not say ok - the restored pack is damaged");
            }
        }

        var tables = Tables(connection);
        var missing = RequiredTables.Where(name => !tables.Contains(name)).ToArray();
        if (missing.Length > 0)
        {
            return NtfyAuthRead.Refused($"no {string.Join(", ", missing)} table - this is not an ntfy auth database ({tables.Count.ToString(CultureInfo.InvariantCulture)} table(s) found)");
        }

        var users = ReadUsers(connection, HasTombstones(connection));
        var grants = ReadGrants(connection);
        return users.Count > MaximumRows || grants.Count > MaximumRows ? NtfyAuthRead.Refused("holds more than 100000 users or grants, which no ntfy auth database does") : NtfyAuthRead.Of(new(users, grants));
    }

    private static HashSet<string> Tables(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' LIMIT 100001";
        return Names(command);
    }

    private static bool HasTombstones(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info('user') LIMIT 100001";
        return Names(command).Contains("deleted");
    }

    private static HashSet<string> Names(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static Dictionary<string, NtfyAuthUser> ReadUsers(SqliteConnection connection, bool tombstones)
    {
        using var command = connection.CreateCommand();
        if (tombstones)
        {
            command.CommandText = "SELECT user, id, COALESCE(length(pass), 0), role, deleted IS NOT NULL FROM user LIMIT 100001";
        }
        else
        {
            command.CommandText = "SELECT user, id, COALESCE(length(pass), 0), role, 0 FROM user LIMIT 100001";
        }

        using var reader = command.ExecuteReader();
        var users = new Dictionary<string, NtfyAuthUser>(StringComparer.Ordinal);
        while (reader.Read())
        {
            users[reader.GetString(0)] = new(reader.GetString(1), (int)Math.Min(reader.GetInt64(2), int.MaxValue), reader.GetString(3), reader.GetInt64(4) != 0);
        }

        return users;
    }

    private static HashSet<(string UserId, string Topic)> ReadGrants(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT user_id, topic FROM user_access WHERE read = 1 LIMIT 100001";
        using var reader = command.ExecuteReader();
        var grants = new HashSet<(string, string)>();
        while (reader.Read())
        {
            grants.Add((reader.GetString(0), reader.GetString(1)));
        }

        return grants;
    }
}
