using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a restored ntfy auth database is accepted only when it still authenticates the declared devices, and that checking it changes nothing beside it.</summary>
public sealed class NtfyRestoreTests
{
    [Fact]
    public async Task A_healthy_database_is_proven_names_the_declared_devices_and_leaves_the_directory_untouched()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet", "spare", "backup");
        var before = db.Listing();

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("OK 2 device user(s) restored with a read grant on alerts: phone, tablet (4 user(s) in the database)\n");
        db.Listing().ShouldBe(before);
    }

    [Fact]
    public async Task The_standby_server_expects_only_its_own_devices()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("spare");

        // Act
        var run = await db.Verify(server: "standby");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldContain("OK 1 device user(s)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_database_without_the_tombstone_column_is_read_as_having_no_tombstones()
    {
        // Arrange
        using var db = NtfyAuthFile.WithoutTombstoneColumn("phone", "tablet");

        // Act, Assert
        var verification = await db.Verify();
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_device_is_named_and_the_count_of_restored_users_is_given()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone");

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL tablet: declared and absent from the restored database (1 user(s) restored) - that phone would 401 on the alert channel\n");
    }

    [Fact]
    public async Task A_device_without_a_read_grant_on_the_topic_is_refused_but_an_admin_is_not()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone");
        db.AddUser("tablet", NtfyAuthFile.Hash, "user", "other-topic");

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL tablet: no read grant on topic alerts - ntfy runs deny-all, so a row without the grant is silence\n");

        using var admin = NtfyAuthFile.WithUsers("phone");
        admin.AddUser("tablet", NtfyAuthFile.Hash, "admin", null);
        var verification = await admin.Verify();
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_tombstoned_device_and_a_device_whose_hash_did_not_survive_are_refused()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone");
        db.AddUser("tablet", string.Empty, "user", NtfyAuthFile.Topic);
        db.Tombstone("phone");

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(1, "FAIL phone: tombstoned (user.deleted is set)");
        run.Error.ShouldContain("FAIL tablet: password hash did not survive (0 chars)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_not_an_ntfy_database_is_refused()
    {
        // Arrange
        using var db = new NtfyAuthFile();
        db.CreateUnrelated();

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL the restored database: no user, user_access table - this is not an ntfy auth database (1 table(s) found)\n");
    }

    [Fact]
    public async Task An_absent_zero_byte_truncated_and_garbage_file_each_fail_and_nothing_is_created()
    {
        // Arrange
        using var db = new NtfyAuthFile();

        // Act
        var absent = await db.Verify();

        // Assert
        absent.ShouldNotLeakSecrets();
        absent.Error.ShouldContain("no such file - the restore produced nothing", StringComparison.Ordinal);

        await File.WriteAllBytesAsync(db.Database, [], TestContext.Current.CancellationToken);
        var verification = await db.Verify();
        verification.ShouldNotLeakSecrets();
        verification.Error.ShouldContain("zero bytes", StringComparison.Ordinal);

        await File.WriteAllBytesAsync(db.Database, "SQLite format 3\0 a truncated pack from a broken repository"u8.ToArray(), TestContext.Current.CancellationToken);
        var garbage = await db.Verify();
        garbage.ShouldNotLeakSecrets();
        garbage.ShouldFail(1, "sqlite cannot read it");

        File.Delete(db.Database);
        db.Create(true, "phone", "tablet");
        for (var index = 0; index < 400; index++)
        {
            db.AddUser("filler-" + index, NtfyAuthFile.Hash, "user", "t" + index);
        }

        var bytes = await File.ReadAllBytesAsync(db.Database, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(db.Database, bytes.AsMemory(0, bytes.Length / 2).ToArray(), TestContext.Current.CancellationToken);
        var truncated = await db.Verify();
        truncated.ShouldNotLeakSecrets();
        truncated.ExitCode.ShouldBe(1);
        Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(db.Database)!).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray().ShouldBe(["auth.db", "ntfy.yml"]);
    }

    [Fact]
    public async Task A_database_that_opens_but_fails_its_integrity_check_is_refused()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");
        for (var index = 0; index < 300; index++)
        {
            db.AddUser("filler-" + index, NtfyAuthFile.Hash, "user", null);
        }

        var bytes = await File.ReadAllBytesAsync(db.Database, TestContext.Current.CancellationToken);
        bytes[(6 * 4096) + 2048] ^= 0xFF;
        await File.WriteAllBytesAsync(db.Database, bytes, TestContext.Current.CancellationToken);

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL the restored database: sqlite integrity_check does not say ok - the restored pack is damaged\n");
    }

    [Fact]
    public async Task A_file_larger_than_the_bound_is_refused_without_being_opened()
    {
        // Arrange
        using var db = new NtfyAuthFile();
        await using (var stream = new FileStream(db.Database, FileMode.CreateNew, FileAccess.Write))
        {
            stream.SetLength(257L << 20);
        }

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL the restored database: is larger than 256 MiB, which no ntfy auth database is\n");
    }

    [Theory]
    [InlineData(100_001, 0)]
    [InlineData(2, 100_001)]
    public async Task A_database_with_more_rows_than_the_bound_is_refused(int users, int grants)
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");
        db.AddMany(users - 2, grants);

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL the restored database: holds more than 100000 users or grants, which no ntfy auth database does\n");
    }

    [Fact]
    public void A_missing_native_library_is_a_refusal_and_never_a_crash()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone");

        // Act
        var read = NtfyAuthDatabase.Read(db.Database, static () => throw new DllNotFoundException("e_sqlite3"));

        // Assert
        read.Snapshot.ShouldBeNull();
        read.Failure.ShouldBe("the SQLite native library (libe_sqlite3 / e_sqlite3.dll / libe_sqlite3.dylib) could not be loaded; it must sit beside the executable");
    }

    [Fact]
    public async Task A_pending_write_ahead_log_makes_the_main_file_stale_and_is_refused_without_touching_it()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");
        await File.WriteAllBytesAsync(db.PathOf("auth.db-wal"), [1, 2, 3], TestContext.Current.CancellationToken);
        var before = db.Listing();

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(1, "write-ahead log sits beside the file");
        db.Listing().ShouldBe(before);
    }

    [Fact]
    public async Task An_empty_write_ahead_log_does_not_make_the_file_stale()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");

        // Act
        await File.WriteAllBytesAsync(db.PathOf("auth.db-wal"), [], TestContext.Current.CancellationToken);

        // Assert
        var verification = await db.Verify();
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(0);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_database_that_is_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");
        File.Move(db.Database, db.PathOf("real.db"));
        File.CreateSymbolicLink(db.Database, db.PathOf("real.db"));

        // Act
        var run = await db.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(1, "is a symbolic link");
    }

    [Fact]
    public async Task A_declaration_in_which_no_device_reads_the_topic_asserts_nothing_and_fails()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");

        // Act
        var run = await db.Verify(topic: "unknown-topic");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(2, "the drill would assert nothing");
    }

    [Fact]
    public async Task An_invalid_declaration_is_refused_before_the_database_is_opened()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone", "tablet");

        // Act
        var run = await db.Verify(NtfyAuthFile.Declaration.Replace("version: 1", "version: 2", StringComparison.Ordinal));

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Invalid ntfy declaration: Only version 1 is supported.\n");
    }

    [Fact]
    public async Task A_missing_declaration_is_refused_without_a_path_in_the_message()
    {
        // Arrange
        using var db = NtfyAuthFile.WithUsers("phone");

        // Act
        var run = await InventoryCommandHarness.Invoke(["ntfy", "restore", "verify", "--site", db.PathOf("absent.yml"), "--database", db.Database, "--topic", "alerts"]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Invalid ntfy declaration.\n");
    }
}
