using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which credentials a check of the fleet may use.</summary>
[Trait(TestTraitNames.CapabilityName, "FleetCredentials")]
[SupportedOSPlatform("linux")]
public sealed class FleetCredentialTests : IDisposable
{
    private const string OwnDesktop =
        $"RESTIC_REPOSITORY=rest:https://backup.example.invalid/desktop/files\nRESTIC_PASSWORD={BackupScenario.RepositoryPassword}\nRESTIC_REST_USERNAME=desktop\nRESTIC_REST_PASSWORD={BackupScenario.AccountPassword}\n";

    private static readonly BackupCheckOptions OnlyFiles = new() { UsesOnlyCredentialFiles = true };

    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task A_restore_proof_takes_the_passwords_from_the_vault_although_a_credential_file_has_them()
    {
        // Arrange
        _scenario.WriteEnvironment(OwnDesktop);

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed]);
        _scenario.VaultRuns.Count.ShouldBe(3);
        _scenario.ResticRuns.ShouldAllSatisfy(static run => run.StartInfo.Environment["RESTIC_PASSWORD"].ShouldBe("key of desktop repository"));
    }

    [LinuxFact]
    public async Task A_restore_proof_with_a_locked_vault_is_refused_although_a_credential_file_has_the_passwords()
    {
        // Arrange
        _scenario.WriteEnvironment(OwnDesktop);
        _scenario.VaultIsUnlocked = false;

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.ShouldBe([new BackupFinding("desktop", BackupVerdict.Refused, "The vault is locked. Unlock it and try again.")]);
        _scenario.ResticRuns.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_restore_proof_can_be_limited_to_the_credential_files()
    {
        // Arrange
        _scenario.WriteEnvironment(OwnDesktop);
        _scenario.Options = OnlyFiles;

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed]);
        _scenario.VaultRuns.ShouldBeEmpty();
        _scenario.ResticRuns.ShouldAllSatisfy(static run => run.StartInfo.Environment["RESTIC_PASSWORD"].ShouldBe(BackupScenario.RepositoryPassword));
    }

    [LinuxFact]
    public async Task A_machine_without_a_credential_file_is_refused_without_hiding_the_others()
    {
        // Arrange
        _scenario.Options = OnlyFiles;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.Select(static finding => (finding.Name, finding.Verdict)).ShouldBe(
            [("desktop", BackupVerdict.Refused), ("laptop", BackupVerdict.Passed), ("spare", BackupVerdict.Dormant)]);
        findings[0].Message.ShouldBe("No readable credential file of this machine belongs to the account of the repository.");
        _scenario.VaultRuns.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_restore_proof_without_a_credential_file_is_refused_and_does_not_start_the_vault()
    {
        // Arrange
        _scenario.Options = OnlyFiles;

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
