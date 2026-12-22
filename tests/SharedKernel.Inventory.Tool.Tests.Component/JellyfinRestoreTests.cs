using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a restored Jellyfin backup archive is accepted only when it is whole, restorable into the pinned server, written with the database and holds accounts.</summary>
public sealed class JellyfinRestoreTests
{
    [Fact]
    public async Task A_whole_archive_is_proven_and_the_line_that_the_site_reads_names_the_account_count()
    {
        // Arrange
        using var backup = JellyfinBackup.WithWholeArchive();

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("OK 2 account(s) in jellyfin-backup-20260831024500.zip, written by Jellyfin 10.11.11 on 2026-08-31T02:45:00+02:00\n");
    }

    [Fact]
    public async Task Pascal_case_keys_and_the_absence_of_a_pinned_version_are_accepted()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(pascal: true, version: "10.12.0");

        // Act
        var run = await backup.Verify(deployed: null);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldContain("written by Jellyfin 10.12.0", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_directory_and_an_absent_directory_are_failures_not_passes()
    {
        // Arrange
        using var backup = new JellyfinBackup();

        // Act
        var empty = await backup.Verify();

        // Assert
        empty.ShouldNotLeakSecrets();
        empty.ExitCode.ShouldBe(1);
        empty.Error.ShouldStartWith("FAIL no .zip in the restore directory: restic exits 0 having restored nothing", StringComparison.Ordinal);

        Directory.Delete(backup.Root);
        var absent = await backup.Verify();
        absent.ShouldNotLeakSecrets();
        absent.ExitCode.ShouldBe(1);
        absent.Error.ShouldStartWith("FAIL the restore directory is not a directory", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_zero_byte_file_and_a_file_that_is_not_a_zip_are_failures()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        var path = Path.Join(backup.Root, "empty.zip");

        // Act
        await File.WriteAllBytesAsync(path, [], TestContext.Current.CancellationToken);
        var verification = await backup.Verify();

        // Assert
        verification.ShouldNotLeakSecrets();
        verification.Error.ShouldBe("FAIL empty.zip is empty\n");

        await File.WriteAllBytesAsync(path, "this is not an archive"u8.ToArray(), TestContext.Current.CancellationToken);
        var run = await backup.Verify();
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("FAIL empty.zip is not a readable zip archive", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_whose_bytes_changed_after_the_archive_was_written_fails_its_crc()
    {
        // Arrange
        using var backup = JellyfinBackup.WithMemberBytesChanged();

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL jellyfin-backup-20260831024500.zip: member 'Database/Users.json' fails its CRC\n");
    }

    [Fact]
    public async Task A_damaged_central_directory_is_a_failure_and_never_a_crash()
    {
        // Arrange
        using var backup = JellyfinBackup.WithDamagedCentralDirectory();

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("FAIL jellyfin-backup-20260831024500.zip is not a readable zip archive", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_archive_with_no_member_is_a_failure()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(name: "empty-members.zip", members: []);

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL empty-members.zip holds no member\n");
    }

    [Fact]
    public async Task An_archive_that_lost_its_tail_is_refused()
    {
        // Arrange
        using var backup = JellyfinBackup.WithoutItsTail();

        // Act
        var verification = await backup.Verify();

        // Assert
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData("10.12.0", false)]
    [InlineData("10.11.12.0", false)]
    [InlineData("10.11.4", true)]
    [InlineData("10.11.11.0", true)]
    [InlineData("10.11.11", true)]
    public async Task An_archive_from_a_newer_server_is_refused_and_a_four_part_version_equal_to_the_pin_is_not(string version, bool accepted)
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(version: version);

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(accepted ? 0 : 1, run.Error);
        if (!accepted)
        {
            run.Error.ShouldContain("NEWER server", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("10.x", "10.11.11")]
    [InlineData("10.11.11", "latest")]
    [InlineData("10..1", "10.11.11")]
    [InlineData("99999999999.1", "10.11.11")]
    public async Task A_version_that_cannot_be_compared_is_a_failure(string written, string deployed)
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(version: written);

        // Act
        var run = await backup.Verify(deployed: deployed);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(1, "is not a version this drill can compare");
    }

    [Fact]
    public async Task An_archive_without_the_database_and_one_with_no_accounts_are_refused()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(database: false);

        // Act, Assert
        var withoutDatabase = await backup.Verify();
        withoutDatabase.ShouldNotLeakSecrets();
        withoutDatabase.Error.ShouldContain("written without the database", StringComparison.Ordinal);

        backup.Write(users: 0);
        var run = await backup.Verify();
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("FAIL 0 account(s) in Database/Users.json, expected at least 1", StringComparison.Ordinal);

        var emptyAccepted = await backup.Verify(minimum: 0);
        emptyAccepted.ShouldNotLeakSecrets();
        emptyAccepted.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("manifest.json")]
    [InlineData("Database/Users.json")]
    public async Task A_missing_member_is_a_failure_that_names_the_member(string member)
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write(omit: member);

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldFail(1, member);
        run.Error.ShouldContain("absent", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Members_that_are_not_the_expected_JSON_are_failures()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write("bad.zip", ("manifest.json", "[1]"), ("Database/Users.json", "[]"));

        // Act, Assert
        var notAnObject = await backup.Verify();
        notAnObject.ShouldNotLeakSecrets();
        notAnObject.Error.ShouldContain("did not parse to an object", StringComparison.Ordinal);

        backup.Write("bad.zip", ("manifest.json", """{"serverVersion":"10.11.11","options":{"database":true}}"""), ("Database/Users.json", "{}"));
        var notAnArray = await backup.Verify();
        notAnArray.ShouldNotLeakSecrets();
        notAnArray.Error.ShouldContain("did not parse to an array", StringComparison.Ordinal);

        backup.Write("bad.zip", ("manifest.json", "{not json"), ("Database/Users.json", "[]"));
        var unparseable = await backup.Verify();
        unparseable.ShouldNotLeakSecrets();
        unparseable.ExitCode.ShouldBe(1);

        backup.Write("bad.zip", ("manifest.json", """{"options":{"database":true}}"""), ("Database/Users.json", "[]"));
        var withoutVersion = await backup.Verify();
        withoutVersion.ShouldNotLeakSecrets();
        withoutVersion.Error.ShouldContain("names no server version", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"serverVersion":12,"options":{"database":true},"dateCreated":5}""", 0, "OK 1 account(s) in shapes.zip, written by Jellyfin 12 on 5")]
    [InlineData("""{"serverVersion":"12","options":{"database":true}}""", 0, "written by Jellyfin 12 on an unrecorded date")]
    [InlineData("""{"serverVersion":null,"options":{"database":true}}""", 1, "names no server version")]
    [InlineData("""{"serverVersion":"","options":{"database":true}}""", 1, "names no server version")]
    [InlineData("""{"serverVersion":"1","options":null}""", 1, "written without the database")]
    [InlineData("""{"serverVersion":"1","options":[]}""", 1, "written without the database")]
    [InlineData("""{"serverVersion":"1","options":{"database":"true"}}""", 1, "written without the database")]
    [InlineData("""{"serverVersion":"1","options":{"Database":true}}""", 0, "OK 1 account(s)")]
    [InlineData("""{"serverVersion":"1","options":{"database":true},"dateCreated":""}""", 0, "on an unrecorded date")]
    [InlineData("""{"serverVersion":"1","options":{"database":true},"dateCreated":"2026-01-02"}""", 0, "on 2026-01-02")]
    [InlineData("""{"serverVersion":"1","options":{"database":true},"dateCreated":null}""", 0, "on an unrecorded date")]
    [InlineData("""{"serverVersion":true,"options":{"database":true}}""", 0, "written by Jellyfin true")]
    [InlineData("""{"serverVersion":"1","options":{"database":false}}""", 1, "written without the database")]
    [InlineData("""{"options":{"database":true}}""", 1, "names no server version")]
    public async Task The_shape_of_the_manifest_decides_what_is_read_from_it(string manifest, int exit, string expected)
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write("shapes.zip", ("manifest.json", manifest), ("Database/Users.json", """[{"Username":"a"}]"""));

        // Act
        var run = await backup.Verify(deployed: null);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(exit, run.Error);
        var transcript = run.Output + run.Error;
        transcript.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_larger_than_the_bound_is_refused_without_being_read_into_memory()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write("large.zip", ("manifest.json", """{"serverVersion":"1","options":{"database":true}}"""), ("Database/Users.json", "[]" + new string(' ', 17 << 20)));

        // Act
        var run = await backup.Verify(deployed: null);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL large.zip: Database/Users.json is absent, too large, or did not parse to an array\n");
    }

    [Fact]
    public async Task Windows_separators_and_case_in_member_names_are_matched()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        backup.Write("win.zip", ("MANIFEST.json", """{"serverVersion":"10.11.11","options":{"database":true}}"""), ("database\\users.json", """[{"Username":"a"}]"""));

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldBe("OK 1 account(s) in win.zip, written by Jellyfin 10.11.11 on an unrecorded date\n");
    }

    [Fact]
    public async Task The_newest_archive_is_the_one_that_is_verified_even_when_an_older_one_holds_more_accounts()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        var old = backup.Write("nested/jellyfin-backup-20260101000000.zip", users: 9);
        backup.Write("jellyfin-backup-20260831024500.zip", users: 2);
        File.SetLastWriteTimeUtc(old, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var run = await backup.Verify();

        // Assert
        run.ShouldNotLeakSecrets();
        run.Output.ShouldStartWith("OK 2 account(s) in jellyfin-backup-20260831024500.zip", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_link_is_not_followed_either_as_the_directory_or_as_an_archive()
    {
        // Arrange
        using var backup = new JellyfinBackup();
        using var elsewhere = new JellyfinBackup();
        var real = elsewhere.Write();
        File.CreateSymbolicLink(Path.Join(backup.Root, "linked.zip"), real);

        // Act
        var archive = await backup.Verify();

        // Assert
        archive.ShouldNotLeakSecrets();
        archive.ExitCode.ShouldBe(1);
        archive.Error.ShouldStartWith("FAIL no .zip", StringComparison.Ordinal);

        var linkedRoot = Path.Join(elsewhere.Root, "root-link");
        Directory.CreateSymbolicLink(linkedRoot, elsewhere.Root);
        var run = await InventoryCommandHarness.Invoke(["jellyfin", "restore", "verify", "--directory", linkedRoot]);
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("FAIL the restore directory is not a directory", StringComparison.Ordinal);
    }
}
