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

    [LinuxTheory]
    [InlineData("laptop/system", "laptop/system", false)]
    [InlineData("laptop/system", "laptop/system", true)]
    [InlineData("laptop", "laptop", false)]
    [InlineData("laptop", "laptop/", true)]
    public async Task The_file_of_the_exact_repository_comes_before_another_file_of_its_account(string repository, string address, bool isLocal)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(address);
        _scenario.ListOnlyLaptop(repository);
        _scenario.AddSource("exact", address, "exact-value");
        _scenario.Options = isLocal ? OnlyFiles : null;

        // Act
        var findings = await _scenario.CheckFleet();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
        var environment = _scenario.ResticRuns.ShouldHaveSingleItem().StartInfo.Environment;
        environment["RESTIC_REPOSITORY"].ShouldBe("rest:https://backup.example.invalid/" + repository);
        environment["RESTIC_PASSWORD"].ShouldBe("exact-value");
        _scenario.VaultRuns.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Without_a_file_of_the_exact_repository_the_first_file_of_the_account_is_used()
    {
        // Arrange
        _scenario.ListOnlyLaptop("laptop/system");
        _scenario.AddSource("other", "laptop/third", "third-value");

        // Act
        await _scenario.CheckFleet();

        // Assert
        _scenario.ResticRuns.ShouldHaveSingleItem().StartInfo.Environment["RESTIC_PASSWORD"].ShouldBe(BackupScenario.RepositoryPassword);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
