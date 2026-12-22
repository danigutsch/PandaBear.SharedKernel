namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the backup mount is decided from supplied evidence alone, with no credential and no request, and that a dead mount fails the confirmation.</summary>
public sealed class HomeAssistantBackupTargetTests
{
    private const string Section = "backupTarget:\n  name: nas_backups\n  server: nas.example.test\n  path: /export/ha-backups";

    [Theory]
    [InlineData("""{"mounts":[],"default_backup_mount":null}""", "create: nas_backups -> nas.example.test:/export/ha-backups\nset-default: nas_backups -> nas.example.test:/export/ha-backups\n2 change(s) pending.")]
    [InlineData("""{"mounts":[{"name":"nas_backups","type":"nfs","usage":"backup","server":"nas.example.test","path":"/export/other","state":"active"}],"default_backup_mount":"nas_backups"}""", "update: nas_backups -> nas.example.test:/export/ha-backups\n1 change(s) pending.")]
    [InlineData("""{"mounts":[{"name":"nas_backups","type":"cifs","usage":"backup","server":"nas.example.test","path":"/export/ha-backups"}],"default_backup_mount":"nas_backups"}""", "update: nas_backups -> nas.example.test:/export/ha-backups\n1 change(s) pending.")]
    [InlineData("""{"mounts":[{"name":"nas_backups","type":"nfs","usage":"media","server":"nas.example.test","path":"/export/ha-backups"}],"default_backup_mount":"nas_backups"}""", "update: nas_backups -> nas.example.test:/export/ha-backups\n1 change(s) pending.")]
    [InlineData("""{"mounts":[{"name":"nas_backups","type":"nfs","usage":"backup","server":"nas.example.test","path":"/export/ha-backups","state":"active"}],"default_backup_mount":"local"}""", "set-default: nas_backups -> nas.example.test:/export/ha-backups\n1 change(s) pending.")]
    [InlineData("""{"mounts":[{"name":"nas_backups","type":"nfs","usage":"backup","server":"nas.example.test","path":"/export/ha-backups","state":"active"}],"default_backup_mount":"nas_backups"}""", "No changes.")]
    public async Task Plan_lists_what_is_not_yet_true_and_verify_fails_on_it_without_any_credential_or_request(string live, string expected)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var path = f.Scratch("mounts.json");
        await File.WriteAllTextAsync(path, live, TestContext.Current.CancellationToken);

        // Act
        var plan = await f.Run("backup-target", "plan", f.Declaration(null, null, Section), false, "--live", path);

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldHaveRevokedEveryGrant();
        plan.ExitCode.ShouldBe(0, plan.Output);
        plan.Output.ReplaceLineEndings("\n").TrimEnd().ShouldBe(expected);
        var verify = await f.Run("backup-target", "verify", f.Declaration(null, null, Section), false, "--live", path);
        verify.ShouldNotLeakSecrets();
        verify.ShouldHaveRevokedEveryGrant();
        verify.ExitCode.ShouldBe(expected == "No changes." ? 0 : 1, verify.Output);
        f.SecretReads.ShouldBeEmpty();
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("active", 0)]
    [InlineData("failed", 1)]
    [InlineData("", 1)]
    public async Task Confirm_requires_an_active_mount_because_a_declared_but_dead_target_writes_nowhere(string state, int exit)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var path = f.Scratch("mounts.json");
        var mount = string.IsNullOrEmpty(state) ? string.Empty : $",\"state\":\"{state}\"";
        await File.WriteAllTextAsync(path, $$"""{"mounts":[{"name":"nas_backups","type":"nfs","usage":"backup","server":"nas.example.test","path":"/export/ha-backups"{{mount}}}],"default_backup_mount":"nas_backups"}""", TestContext.Current.CancellationToken);

        // Act
        var result = await f.Run("backup-target", "confirm", f.Declaration(null, null, Section), false, "--live", path);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(exit, result.Output);
        if (exit == 1)
        {
            result.Output.ShouldContain("must be active", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Confirm_fails_while_the_mount_is_missing_and_prints_nothing_of_a_hostile_state()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var path = f.Scratch("mounts.json");

        // Act
        await File.WriteAllTextAsync(path, """{"mounts":[],"default_backup_mount":null}""", TestContext.Current.CancellationToken);
        var confirmed = await f.Run("backup-target", "confirm", f.Declaration(null, null, Section), false, "--live", path);

        // Assert
        confirmed.ShouldNotLeakSecrets();
        confirmed.ShouldHaveRevokedEveryGrant();
        confirmed.ExitCode.ShouldBe(1);
        await File.WriteAllTextAsync(path, """{"mounts":[{"name":"nas_backups","type":"nfs","usage":"backup","server":"nas.example.test","path":"/export/ha-backups","state":"active\u001b[31m"}],"default_backup_mount":"nas_backups"}""", TestContext.Current.CancellationToken);
        var hostile = await f.Run("backup-target", "confirm", f.Declaration(null, null, Section), false, "--live", path);
        hostile.ShouldNotLeakSecrets();
        hostile.ShouldHaveRevokedEveryGrant();
        hostile.ExitCode.ShouldBe(1);
        hostile.Output.ShouldContain("mount state: unknown", StringComparison.Ordinal);
        hostile.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"mounts":5}""")]
    [InlineData("not json")]
    public async Task Evidence_that_is_not_a_mount_listing_is_a_failure_and_never_a_pass(string live)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var path = f.Scratch("mounts.json");

        // Act
        await File.WriteAllTextAsync(path, live, TestContext.Current.CancellationToken);
        var verified = await f.Run("backup-target", "verify", f.Declaration(null, null, Section), false, "--live", path);

        // Assert
        verified.ShouldNotLeakSecrets();
        verified.ShouldHaveRevokedEveryGrant();
        verified.ExitCode.ShouldBe(2);
        var planned = await f.Run("backup-target", "plan", f.Declaration(null, null, Section), false, "--live", f.Scratch("missing.json"));
        planned.ShouldNotLeakSecrets();
        planned.ShouldHaveRevokedEveryGrant();
        planned.ExitCode.ShouldBe(2);
    }
}
