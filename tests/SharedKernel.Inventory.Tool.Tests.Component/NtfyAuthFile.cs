using Microsoft.Data.Sqlite;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A restored ntfy auth database in a temporary directory, built with the schema that ntfy writes, and a way to verify it.</summary>
internal sealed class NtfyAuthFile : IDisposable
{
    /// <summary>The topic that every device reads.</summary>
    public const string Topic = "alerts";

    /// <summary>The declaration of two devices and one that is only on the standby.</summary>
    public const string Declaration = """
        version: 1
        servers:
          primary: https://ntfy.example.test
          standby: https://standby.example.test
        devices:
          - name: phone
            passwordRef: PHONE_REF
            reads:
              - server: primary
                topic: alerts
          - name: tablet
            passwordRef: TABLET_REF
            reads:
              - server: primary
                topic: alerts
          - name: spare
            passwordRef: SPARE_REF
            reads:
              - server: standby
                topic: alerts
        """;

    /// <summary>A hash of the length that bcrypt writes.</summary>
    public static readonly string Hash = "$2a$10$" + new string('x', 53);

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the path of the restored database.</summary>
    public string Database => Path.Join(directory.Path, "auth.db");

    /// <summary>Gets the path of the declaration.</summary>
    public string Site => Path.Join(directory.Path, "ntfy.yml");

    /// <summary>Creates a restored database whose <c>user</c> table has the <c>deleted</c> column and holds the users, each with a read grant on <see cref="Topic"/>.</summary>
    /// <param name="names">The user names.</param>
    public static NtfyAuthFile WithUsers(params string[] names)
    {
        var file = new NtfyAuthFile();
        file.Create(true, names);
        return file;
    }

    /// <summary>Creates a restored database from before ntfy kept tombstones: its <c>user</c> table has no <c>deleted</c> column.</summary>
    /// <param name="names">The user names.</param>
    public static NtfyAuthFile WithoutTombstoneColumn(params string[] names)
    {
        var file = new NtfyAuthFile();
        file.Create(false, names);
        return file;
    }

    /// <summary>Creates the database with ntfy's tables and the given users, each with a read grant on <see cref="Topic"/>.</summary>
    /// <param name="withTombstones">Whether the <c>user</c> table has the <c>deleted</c> column.</param>
    /// <param name="names">The user names.</param>
    public void Create(bool withTombstones, params string[] names)
    {
        using (var connection = Open())
        {
            using var users = connection.CreateCommand();
            if (withTombstones)
            {
                users.CommandText = "CREATE TABLE user (id TEXT PRIMARY KEY, user TEXT NOT NULL, pass TEXT NOT NULL, role TEXT NOT NULL, deleted INT)";
            }
            else
            {
                users.CommandText = "CREATE TABLE user (id TEXT PRIMARY KEY, user TEXT NOT NULL, pass TEXT NOT NULL, role TEXT NOT NULL)";
            }

            users.ExecuteNonQuery();
            using var access = connection.CreateCommand();
            access.CommandText = "CREATE TABLE user_access (user_id TEXT NOT NULL, topic TEXT NOT NULL, read INT NOT NULL, write INT NOT NULL, PRIMARY KEY (user_id, topic))";
            access.ExecuteNonQuery();
        }

        foreach (var name in names)
        {
            AddUser(name, Hash, "user", Topic);
        }
    }

    /// <summary>Creates a database that holds an unrelated table only.</summary>
    public void CreateUnrelated()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE something_else (a TEXT)";
        command.ExecuteNonQuery();
    }

    /// <summary>Adds a user and, when a topic is given, a read grant.</summary>
    /// <param name="name">The user name.</param>
    /// <param name="hash">The stored password hash.</param>
    /// <param name="role">The role.</param>
    /// <param name="topic">The topic that the user may read, or <see langword="null"/> for none.</param>
    public void AddUser(string name, string hash, string role, string? topic)
    {
        using var connection = Open();
        using var user = connection.CreateCommand();
        user.CommandText = "INSERT INTO user (id, user, pass, role) VALUES ($id, $name, $hash, $role)";
        Bind(user, ("$id", "id-" + name), ("$name", name), ("$hash", hash), ("$role", role));
        user.ExecuteNonQuery();
        if (topic is not null)
        {
            using var grant = connection.CreateCommand();
            grant.CommandText = "INSERT INTO user_access (user_id, topic, read, write) VALUES ($id, $topic, 1, 0)";
            Bind(grant, ("$id", "id-" + name), ("$topic", topic));
            grant.ExecuteNonQuery();
        }
    }

    /// <summary>Adds many filler users and grants in one transaction.</summary>
    /// <param name="users">How many users to add.</param>
    /// <param name="grants">How many extra grants to add for the first user.</param>
    public void AddMany(int users, int grants)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < $users) INSERT INTO user (id, user, pass, role) SELECT 'f' || i, 'f' || i, $hash, 'user' FROM n WHERE $users > 0";
        Bind(command, ("$hash", Hash));
        command.Parameters.AddWithValue("$users", users);
        command.ExecuteNonQuery();
        using var access = connection.CreateCommand();
        access.Transaction = transaction;
        access.CommandText = "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < $grants) INSERT INTO user_access (user_id, topic, read, write) SELECT 'id-phone', 't' || i, 1, 0 FROM n WHERE $grants > 0";
        access.Parameters.AddWithValue("$grants", grants);
        access.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Marks a user as tombstoned.</summary>
    /// <param name="name">The user name.</param>
    public void Tombstone(string name)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE user SET deleted = 1700000000 WHERE user = $name";
        Bind(command, ("$name", name));
        command.ExecuteNonQuery();
    }

    /// <summary>Describes every file under the directory by name and content, to prove that a run changed nothing.</summary>
    public string[] Listing()
        => [.. Directory.EnumerateFileSystemEntries(directory.Path, "*", SearchOption.AllDirectories).Where(path => path != Site).OrderBy(static path => path, StringComparer.Ordinal)
            .Select(static path => path + ":" + (File.Exists(path) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))) : "dir"))];

    /// <summary>Writes a path beside the database.</summary>
    /// <param name="name">The relative name.</param>
    public string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Verifies the database against the declaration and rejects a transcript that discloses a hash or a path.</summary>
    /// <param name="declaration">The declaration text.</param>
    /// <param name="topic">The topic argument.</param>
    /// <param name="server">The server argument.</param>
    public async Task<CommandRun> Verify(string declaration = Declaration, string topic = Topic, string server = "primary")
    {
        await File.WriteAllTextAsync(Site, declaration, TestContext.Current.CancellationToken);
        var run = await InventoryCommandHarness.Invoke(["ntfy", "restore", "verify", "--site", Site, "--database", Database, "--topic", topic, "--server", server]);
        var transcript = run.Output + run.Error;
        transcript.ShouldNotContain(Hash, StringComparison.Ordinal);
        transcript.ShouldNotContain("$2a$", StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return run;
    }

    /// <inheritdoc/>
    public void Dispose() => directory.Dispose();

    private static void Bind(SqliteCommand command, params (string Name, string Value)[] parameters)
    {
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
    }

    private SqliteConnection Open()
    {
        SQLitePCL.Batteries_V2.Init();
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }
}
