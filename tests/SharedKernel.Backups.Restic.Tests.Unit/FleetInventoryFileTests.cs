using System.Runtime.Versioning;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests where the inventory of the fleet comes from, and that it cannot choose another server than the declared one.</summary>
[Trait(TestTraitNames.CapabilityName, "FleetInventoryFile")]
[SupportedOSPlatform("linux")]
public sealed class FleetInventoryFileTests : IDisposable
{
    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task A_plain_inventory_is_read_without_the_tool_that_decrypts()
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Select(static finding => (finding.Name, finding.Verdict)).ShouldBe(
            [("desktop", BackupVerdict.Passed), ("laptop", BackupVerdict.Passed), ("spare", BackupVerdict.Dormant)]);
        _scenario.Sops.Files.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_restore_proof_reads_the_plain_inventory()
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson);

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed]);
    }

    [LinuxTheory]
    [InlineData("""{ "secret-word": 1, "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "secret-word": { "password": "x" } } }""")]
    [InlineData("""{ "version": 1, "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "secret-word" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "secret-word": { "dormantReason": "x" }, "secret-word": { "dormantReason": "x" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "x", "dormantReason": "secret-word" } } }""")]
    [InlineData("""{ "version": 1, "server": "https://backup.example.invalid/", "machines": { "a": { "dormantReason": "secret-word" }, } }""")]
    [InlineData("secret-word")]
    [InlineData("null")]
    [InlineData("")]
    public async Task An_invalid_plain_inventory_is_refused_without_repeating_its_content(string inventory)
    {
        // Arrange
        _scenario.UsePlainInventory(inventory);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldBe([new BackupFinding("fleet", BackupVerdict.Refused, "config/fleet.json is not a valid fleet inventory. The README describes its format.")]);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("missing")]
    [InlineData("link")]
    [InlineData("linked directory")]
    [InlineData("directory")]
    [InlineData("too large")]
    public async Task A_plain_inventory_that_is_no_regular_file_of_a_limited_size_is_refused(string kind)
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson);
        _scenario.ReplacePlainInventory(kind);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldBe([new BackupFinding("fleet", BackupVerdict.Refused, "config/fleet.json is not a readable file of at most 1 MiB that is reached without links.")]);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_encrypted_document_in_place_of_the_plain_inventory_is_named_as_such()
    {
        // Arrange
        _scenario.UsePlainInventory(SopsSamples.Json([BackupScenario.Recipient]));

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldBe([new BackupFinding("fleet", BackupVerdict.Refused, "config/fleet.json is encrypted with SOPS. Name it *.sops.json and declare fleet.ageIdentityFile, or store it as plain JSON.")]);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_plain_file_in_place_of_the_encrypted_inventory_is_named_as_such()
    {
        // Arrange
        _scenario.WriteRepository(BackupScenario.Inventory, _scenario.InventoryJson);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldBe([new BackupFinding("fleet", BackupVerdict.Refused, "secrets/fleet.sops.json is not encrypted with SOPS. Encrypt it, or name it *.json and remove fleet.ageIdentityFile.")]);
        _scenario.Sops.Files.ShouldBeEmpty();
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("https://other.example.invalid/")]
    [InlineData("https://backup.example.invalid:8443/")]
    [InlineData("https://backup.example.invalid/base")]
    public async Task An_inventory_with_another_server_than_the_declared_one_is_refused_before_credentials_are_read(string server)
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson, server);
        _scenario.WriteEnvironment("not valid");
        File.Delete(Path.Join(_scenario.Home, "bin/restic"));

        // Act
        var status = await _scenario.CheckFleet();
        var proof = await _scenario.ProveMachine();

        // Assert
        const string message = "The server of config/fleet.json is not the one that fleet.server of .config/sharedkernel-backups.json declares.";
        status.ShouldBe([new BackupFinding("fleet", BackupVerdict.Refused, message)]);
        proof.ShouldBe([new BackupFinding("desktop", BackupVerdict.Refused, message)]);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("https://backup.example.invalid", "https://backup.example.invalid.other.example/")]
    [InlineData("https://backup.example.invalid/", "https://backup.example.invalid/base")]
    [InlineData("https://backup.example.invalid/base", "https://backup.example.invalid/base/more")]
    [InlineData("https://backup.example.invalid/base", "https://backup.example.invalid/base-2")]
    [InlineData("https://backup.example.invalid/base", "https://backup.example.invalid/Base")]
    public async Task An_inventory_whose_server_only_resembles_the_declared_one_is_refused(string declared, string server)
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson.Replace("https://backup.example.invalid/", server, StringComparison.Ordinal), declared);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Message.ShouldStartWith("The server of config/fleet.json is not", StringComparison.Ordinal);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_encrypted_inventory_must_have_the_declared_server_too()
    {
        // Arrange
        _scenario.InventoryJson = _scenario.InventoryJson.Replace("https://backup.example.invalid/", "https://other.example.invalid/", StringComparison.Ordinal);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Message.ShouldStartWith("The server of secrets/fleet.sops.json is not", StringComparison.Ordinal);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("https://backup.example.invalid")]
    [InlineData("HTTPS://BACKUP.example.invalid:443/")]
    public async Task Two_spellings_of_one_server_are_the_same(string server)
    {
        // Arrange
        _scenario.UsePlainInventory(_scenario.InventoryJson, server);

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Count.ShouldBe(3);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
