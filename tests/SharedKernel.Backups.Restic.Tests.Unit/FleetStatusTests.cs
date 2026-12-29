using System.Runtime.Versioning;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the age check of the machines of an encrypted inventory.</summary>
[Trait(TestTraitNames.CapabilityName, "FleetStatus")]
[SupportedOSPlatform("linux")]
public sealed class FleetStatusTests : IDisposable
{
    private const string DeskInventory = """
        { "version": 1, "server": "https://backup.example.invalid/", "machines": {
          "desk": { "repository": "desk", "accountPasswordItem": "desk account", "repositoryPasswordItem": "desk repository" } } }
        """;

    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task Every_machine_of_the_inventory_is_reported()
    {
        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Select(static finding => (finding.Name, finding.Verdict)).ShouldBe(
            [("desktop", BackupVerdict.Passed), ("laptop", BackupVerdict.Passed), ("spare", BackupVerdict.Dormant)]);
        findings[2].Message.ShouldBe("The machine is declared dormant.");
    }

    [LinuxFact]
    public async Task A_machine_of_another_account_gets_its_passwords_from_the_vault()
    {
        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.VaultRuns.Select(static run => string.Join('|', run.Arguments)).ShouldBe(
            ["unlocked", "get|--field|login|--|desktop account", "get|--field|key|--|desktop repository"]);
        var environment = _scenario.ResticRuns[0].StartInfo.Environment;
        environment["RESTIC_REPOSITORY"].ShouldBe("rest:https://backup.example.invalid/desktop/files");
        environment["RESTIC_REST_USERNAME"].ShouldBe("desktop");
        environment["RESTIC_REST_PASSWORD"].ShouldBe("login of desktop account");
        environment["RESTIC_PASSWORD"].ShouldBe("key of desktop repository");
        _scenario.ResticRuns.SelectMany(static run => run.Arguments).Any(static argument => argument.Contains("desktop", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task The_own_machine_uses_the_local_credentials()
    {
        // Act
        await _scenario.CheckFleet();

        // Assert
        var environment = _scenario.ResticRuns[1].StartInfo.Environment;
        environment["RESTIC_REPOSITORY"].ShouldBe("rest:https://backup.example.invalid/laptop/other");
        environment["RESTIC_REST_PASSWORD"].ShouldBe(BackupScenario.AccountPassword);
    }

    [LinuxTheory]
    [InlineData("https://other.example.invalid/laptop/files", "laptop")]
    [InlineData("https://backup.example.invalid/elsewhere/files", "laptop")]
    [InlineData("https://backup.example.invalid/laptop/files", "elsewhere")]
    public async Task Local_credentials_of_another_server_or_account_are_not_sent(string repository, string account)
    {
        // Arrange
        _scenario.WriteEnvironment($"RESTIC_REPOSITORY=rest:{repository}\nRESTIC_PASSWORD=local-value\nRESTIC_REST_USERNAME={account}\nRESTIC_REST_PASSWORD=local-value\n");

        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.ResticRuns.SelectMany(static run => run.StartInfo.Environment.Values).Contains("local-value").ShouldBeFalse();
    }

    [LinuxFact]
    public async Task The_vault_gets_only_the_variables_that_it_needs()
    {
        // Act
        await _scenario.CheckFleet();

        // Assert
        var environment = _scenario.VaultRuns[0].StartInfo.Environment;
        environment.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["HOME", "PATH"]);
        environment["HOME"].ShouldBe(_scenario.Home);
        environment["PATH"].ShouldBe("/usr/bin:/bin");
    }

    [LinuxFact]
    public async Task The_vault_gets_the_runtime_directory_of_the_account()
    {
        // Arrange
        var path = Path.Join(_scenario.Root, "runtime");
        Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _scenario.RuntimeDirectory = path;

        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.VaultRuns[0].StartInfo.Environment["XDG_RUNTIME_DIR"].ShouldBe(path);
    }

    [LinuxTheory]
    [InlineData("shared")]
    [InlineData("link")]
    [InlineData("link/")]
    [InlineData("file")]
    [InlineData("missing")]
    public async Task A_runtime_directory_that_is_not_private_to_the_account_is_left_out(string name)
    {
        // Arrange
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(Path.Join(_scenario.Root, "shared"), owner | UnixFileMode.GroupExecute);
        var target = Directory.CreateDirectory(Path.Join(_scenario.Root, "target"), owner);
        Directory.CreateSymbolicLink(Path.Join(_scenario.Root, "link"), target.FullName);
        _scenario.WriteRepository("file", "content");
        File.SetUnixFileMode(Path.Join(_scenario.Root, "file"), owner);
        _scenario.RuntimeDirectory = Path.Join(_scenario.Root, name);

        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.VaultRuns[0].StartInfo.Environment.Keys.ShouldNotContain("XDG_RUNTIME_DIR");
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("/run\0")]
    public async Task A_runtime_directory_that_is_no_absolute_path_is_left_out(string path)
    {
        // Arrange
        _scenario.RuntimeDirectory = path;

        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.VaultRuns[0].StartInfo.Environment.Keys.ShouldNotContain("XDG_RUNTIME_DIR");
    }

    [LinuxFact]
    public async Task A_dormant_machine_does_not_reveal_the_reason_of_the_inventory()
    {
        // Act
        var findings = await _scenario.ProveMachine("spare");

        // Assert
        var finding = findings.ShouldHaveSingleItem();
        finding.Verdict.ShouldBe(BackupVerdict.Failed);
        finding.Message.ShouldBe("The machine is declared dormant.");
    }

    [LinuxFact]
    public async Task A_locked_vault_refuses_only_the_machines_that_need_it()
    {
        // Arrange
        _scenario.VaultIsUnlocked = false;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Refused, BackupVerdict.Passed, BackupVerdict.Dormant]);
        findings[0].Message.ShouldContain("locked", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Unusable_local_credentials_leave_the_machine_to_the_vault()
    {
        // Arrange
        _scenario.WriteEnvironment("not valid");

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Count.ShouldBe(3);
        _scenario.VaultRuns.ShouldContain(static run => run.Arguments[^1] == "laptop repository");
    }

    [LinuxFact]
    public async Task An_inventory_that_cannot_be_decrypted_refuses_the_check()
    {
        // Arrange
        _scenario.DecryptionFails = true;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.ResticRuns.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_machine_without_a_snapshot_fails()
    {
        // Arrange
        _scenario.MachineSnapshots = "[]";

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings[0].Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxFact]
    public async Task An_inventory_for_other_recipients_is_refused_without_decrypting_it()
    {
        // Arrange
        _scenario.WriteRepository(BackupScenario.Inventory, SopsSamples.Json(["age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h"]));

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        var finding = findings.ShouldHaveSingleItem();
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Sops.Files.ShouldBeEmpty();
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("""{ "version": 2, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "http://backup.example.invalid/", "machines": { "a": { "dormantReason": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": {} }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a b": { "dormantReason": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": {} } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": null } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x", "repository": "a/b" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "", "accountPasswordItem": "x", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/", "accountPasswordItem": "x", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a", "accountPasswordItem": "x", "repositoryPasswordItem": "x" }, "b": { "repository": "a", "accountPasswordItem": "x", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/b", "accountPasswordItem": "x", "repositoryPasswordItem": "x", "blockedBy": "y" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x", "blockedBy": " " } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x", "blockedBy": "y\n" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "blockedBy": "y" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/../b", "accountPasswordItem": "x", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/b", "accountPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/b", "accountPasswordItem": "x\n", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "repository": "a/b", "accountPasswordItem": "x", "repositoryPasswordItem": "x" }, "b": { "repository": "a/b", "accountPasswordItem": "x", "repositoryPasswordItem": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "secret-word": "x" } } }""")]
    public async Task An_invalid_inventory_is_refused_without_repeating_its_content(string inventory)
    {
        // Arrange
        _scenario.InventoryJson = inventory;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        var finding = findings.ShouldHaveSingleItem();
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain(BackupScenario.Inventory, StringComparison.Ordinal);
        finding.Message.Contains("secret-word", StringComparison.Ordinal).ShouldBeFalse();
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("https://backup.example.invalid/desk")]
    [InlineData("https://backup.example.invalid/desk/")]
    [InlineData("https://backup.example.invalid/desk/files")]
    public async Task A_repository_at_the_path_of_the_account_uses_the_local_credentials(string repository)
    {
        // Arrange
        _scenario.InventoryJson = DeskInventory;
        _scenario.WriteEnvironment($"RESTIC_REPOSITORY=rest:{repository}\nRESTIC_PASSWORD=local-value\nRESTIC_REST_USERNAME=desk\nRESTIC_REST_PASSWORD=local-value\n");

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
        var environment = _scenario.ResticRuns.ShouldHaveSingleItem().StartInfo.Environment;
        environment["RESTIC_REPOSITORY"].ShouldBe("rest:https://backup.example.invalid/desk");
        environment["RESTIC_REST_USERNAME"].ShouldBe("desk");
        environment["RESTIC_PASSWORD"].ShouldBe("local-value");
        _scenario.VaultRuns.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("https://backup.example.invalid/desktop")]
    [InlineData("https://backup.example.invalid/desktop/desk")]
    [InlineData("https://backup.example.invalid/")]
    public async Task An_account_does_not_own_an_address_that_only_starts_like_its_path(string repository)
    {
        // Arrange
        _scenario.InventoryJson = DeskInventory;
        _scenario.WriteEnvironment($"RESTIC_REPOSITORY=rest:{repository}\nRESTIC_PASSWORD=local-value\nRESTIC_REST_USERNAME=desk\nRESTIC_REST_PASSWORD=local-value\n");

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.ResticRuns.ShouldHaveSingleItem().StartInfo.Environment["RESTIC_PASSWORD"].ShouldBe("key of desk repository");
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
