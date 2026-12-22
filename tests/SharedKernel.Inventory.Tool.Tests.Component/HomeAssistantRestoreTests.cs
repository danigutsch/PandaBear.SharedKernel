namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a restored archive is checked locally first, uploaded only to the declared agent, and confirmed by the appliance's own listing.</summary>
public sealed class HomeAssistantRestoreTests
{
    private const string Section = "restore:\n  agentId: backup.local";
    private const string LocalSection = "restore:\n  agentId: hassio.local";

    [Fact]
    public async Task Verify_uploads_the_newest_archive_to_the_declared_agent_and_reports_its_identity()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var root = f.Scratch("restored");
        var older = await HomeAssistantRestoreArchiveBuilder.Write(Path.Join(root, "a"), "old.tar", "11111111");
        File.SetLastWriteTimeUtc(older, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await HomeAssistantRestoreArchiveBuilder.Write(Path.Join(root, "b"), "new.tar", "22222222");

        // Act
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK backup_id 22222222 dated 2026-08-30T03:30:00+00:00 was accepted by Home Assistant onto backup.local", StringComparison.Ordinal);
        f.Appliance.Core.Uploads.ShouldBe(["backup.local"]);
        f.Appliance.Core.Backups.Keys.ToArray().ShouldBe(["22222222"]);
        f.Appliance.Outstanding.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_empty_tree_is_a_restore_that_did_not_happen_and_no_request_is_made()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var root = f.Scratch("restored");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Join(root, "notes.txt"), "x", TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("No .tar came out of the repository", StringComparison.Ordinal);
        f.ShouldNotHaveBeenContacted();
    }

    [Theory]
    [InlineData(false, true, null, "no backup.json")]
    [InlineData(true, false, null, "payload is not")]
    [InlineData(true, true, "{}", "no usable slug")]
    [InlineData(true, true, """{"slug":"../escape"}""", "no usable slug")]
    [InlineData(true, true, """{"slug":5}""", "no usable slug")]
    [InlineData(true, true, "[]", "not an object")]
    public async Task An_archive_that_is_not_a_supervisor_backup_is_refused_before_anything_is_asked_of_the_appliance(bool metadata, bool payload, string? raw, string reason)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var root = f.Scratch("restored");
        await HomeAssistantRestoreArchiveBuilder.Write(root, "backup.tar", metadata: metadata, payload: payload, raw: raw);

        // Act
        var result = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        f.ShouldNotHaveBeenContacted();
    }

    [Fact]
    public async Task A_file_that_is_not_a_tar_is_a_failure_and_a_refused_upload_reports_only_its_status()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var root = f.Scratch("restored");
        Directory.CreateDirectory(root);

        // Act
        await File.WriteAllTextAsync(Path.Join(root, "bad.tar"), new string('x', 2048), TestContext.Current.CancellationToken);
        var verified = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);

        // Assert
        verified.ShouldNotLeakSecrets();
        verified.ShouldHaveRevokedEveryGrant();
        verified.ExitCode.ShouldBe(1);

        File.Delete(Path.Join(root, "bad.tar"));
        await HomeAssistantRestoreArchiveBuilder.Write(root, "good.tar");
        f.Appliance.Core.UploadRefused = true;
        var refused = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);
        refused.ShouldNotLeakSecrets();
        refused.ShouldHaveRevokedEveryGrant();
        refused.ExitCode.ShouldBe(1);
        refused.Output.ShouldContain("status 400", StringComparison.Ordinal);
        f.Appliance.Core.Backups.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_credential_uploads_nothing_and_the_retry_succeeds()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var root = f.Scratch("restored");
        await HomeAssistantRestoreArchiveBuilder.Write(root, "good.tar");
        f.Secrets["ADMIN_CREDENTIAL"] = "synthetic-wrong";

        // Act, Assert
        var refused = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);
        refused.ShouldNotLeakSecrets();
        refused.ShouldHaveRevokedEveryGrant();
        refused.ExitCode.ShouldBe(1);
        f.Appliance.Core.Uploads.ShouldBeEmpty();
        f.Secrets["ADMIN_CREDENTIAL"] = FakeHomeAssistant.AdministratorPassword;
        var verified = await f.Run("restore", "verify", f.Declaration(null, null, Section), false, "--archive-root", root);
        verified.ShouldNotLeakSecrets();
        verified.ShouldHaveRevokedEveryGrant();
        verified.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Confirm_passes_on_an_appliance_that_lists_the_backup_and_fails_on_a_reachable_one_that_does_not()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var declaration = f.Declaration(null, null, Section);

        // Act
        var empty = await f.Run("restore", "confirm", declaration, false, "abc12345");

        // Assert
        empty.ShouldNotLeakSecrets();
        empty.ShouldHaveRevokedEveryGrant();
        empty.ExitCode.ShouldBe(1);
        empty.Output.ShouldContain("is not listed", StringComparison.Ordinal);

        f.Appliance.Core.Hold("abc12345", "backup.local");
        var listed = await f.Run("restore", "confirm", declaration, false, "abc12345");
        listed.ShouldNotLeakSecrets();
        listed.ShouldHaveRevokedEveryGrant();
        listed.ExitCode.ShouldBe(0, listed.Output);
        listed.Output.ShouldContain("OK abc12345: Home Assistant lists it at backup.local; the drill's copy was left in place.", StringComparison.Ordinal);
        f.Appliance.Commands.ShouldNotContain("backup/delete");
        f.Appliance.Core.Backups.Keys.ToArray().ShouldBe(["abc12345"]);
    }

    [Fact]
    public async Task A_backup_listed_only_at_another_agent_is_a_per_agent_failure_and_not_a_pass()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.elsewhere");

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, "abc12345");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("not listed at backup.local", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_drill_copy_is_removed_only_when_no_other_location_holds_the_backup()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var declaration = f.Declaration(null, null, Section);
        f.Appliance.Core.Hold("abc12345", "backup.local");
        f.Appliance.Core.Hold("abc12345", "hassio.nas_backups");

        // Act
        var refused = await f.Run("restore", "confirm", declaration, false, "abc12345", "--remove-drill-copy");

        // Assert
        refused.ShouldNotLeakSecrets();
        refused.ShouldHaveRevokedEveryGrant();
        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain("nothing was deleted", StringComparison.Ordinal);
        f.Appliance.Commands.ShouldNotContain("backup/delete");
        f.Appliance.Core.Backups["abc12345"].ShouldBe(["backup.local", "hassio.nas_backups"]);

        f.Appliance.Core.Backups["abc12345"].Remove("hassio.nas_backups");
        var removed = await f.Run("restore", "confirm", declaration, false, "abc12345", "--remove-drill-copy");
        removed.ShouldNotLeakSecrets();
        removed.ShouldHaveRevokedEveryGrant();
        removed.ExitCode.ShouldBe(0, removed.Output);
        removed.Output.ShouldContain("the drill's copy on backup.local was removed", StringComparison.Ordinal);
        f.Appliance.Core.Backups.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_delete_that_reports_no_error_and_removes_nothing_is_a_failure()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "backup.local");
        f.Appliance.Core.DeleteIgnored = true;

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, "abc12345", "--remove-drill-copy");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("is still on backup.local", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a b")]
    public async Task An_identifier_that_cannot_be_a_backup_is_refused_before_any_request(string id)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, id);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_or_malformed_listing_fails_the_confirmation()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Refused.Add("backup/info");

        // Act, Assert
        var confirmed = await f.Run("restore", "confirm", f.Declaration(null, null, Section), false, "abc12345");
        confirmed.ShouldNotLeakSecrets();
        confirmed.ShouldHaveRevokedEveryGrant();
        confirmed.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_backup_held_elsewhere_too_loses_only_the_local_copy_through_the_relayed_supervisor_delete()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.local");
        f.Appliance.Core.Hold("abc12345", "hassio.nas_backups");

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, LocalSection), false, "abc12345", "--remove-drill-copy");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("the drill's copy on hassio.local was removed; still held by [hassio.nas_backups]", StringComparison.Ordinal);
        f.Appliance.Commands.ShouldNotContain("backup/delete");
        f.Appliance.Core.Backups["abc12345"].ShouldBe(["hassio.nas_backups"]);
        var sent = f.Appliance.Core.SupervisorRequests.ShouldHaveSingleItem();
        sent["endpoint"]!.GetValue<string>().ShouldBe("/backups/abc12345");
        sent["method"]!.GetValue<string>().ShouldBe("delete");
        sent["data"]!.AsObject().ContainsKey("location").ShouldBeTrue();
        sent["data"]!["location"].ShouldBeNull();
    }

    [Fact]
    public async Task A_scoped_delete_that_took_every_location_is_a_failure_that_names_the_survivors_check()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.local");
        f.Appliance.Core.Hold("abc12345", "hassio.nas_backups");
        f.Appliance.Core.SupervisorDeletesEverywhere = true;

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, LocalSection), false, "abc12345", "--remove-drill-copy");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("is held by [] where [hassio.nas_backups] was expected", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scoped_delete_that_removes_nothing_is_a_failure_and_is_not_retried()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.local");
        f.Appliance.Core.Hold("abc12345", "hassio.nas_backups");
        f.Appliance.Core.SupervisorIgnored = true;

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, LocalSection), false, "abc12345", "--remove-drill-copy");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("is still on hassio.local", StringComparison.Ordinal);
        f.Appliance.Core.SupervisorRequests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_refused_scoped_delete_is_one_clear_failure_and_never_falls_back_to_the_delete_everywhere()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.local");
        f.Appliance.Core.Hold("abc12345", "hassio.nas_backups");
        f.Appliance.Refused.Add("supervisor/api");

        // Act
        var result = await f.Run("restore", "confirm", f.Declaration(null, null, LocalSection), false, "abc12345", "--remove-drill-copy");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("was refused or its outcome is unknown, and it was not retried", StringComparison.Ordinal);
        f.Appliance.Commands.ShouldNotContain("backup/delete");
        f.Appliance.Commands.Count(static c => c == "supervisor/api").ShouldBe(1);
        f.Appliance.Core.Backups["abc12345"].ShouldBe(["hassio.local", "hassio.nas_backups"]);
    }

    [Fact]
    public async Task The_local_copy_alone_is_deleted_with_the_core_command_and_a_scoped_delete_only_serves_local_storage()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Core.Hold("abc12345", "hassio.local");

        // Act
        var alone = await f.Run("restore", "confirm", f.Declaration(null, null, LocalSection), false, "abc12345", "--remove-drill-copy");

        // Assert
        alone.ShouldNotLeakSecrets();
        alone.ShouldHaveRevokedEveryGrant();
        alone.ExitCode.ShouldBe(0, alone.Output);
        alone.Output.ShouldNotContain("still held", StringComparison.Ordinal);
        f.Appliance.Core.SupervisorRequests.ShouldBeEmpty();
        f.Appliance.Core.Backups.ShouldBeEmpty();
    }
}
