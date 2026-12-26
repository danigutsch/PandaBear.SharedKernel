using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the restore of declared files and their comparison with the declaration.</summary>
[Trait(TestTraitNames.CapabilityName, "RestoreProof")]
[SupportedOSPlatform("linux")]
public sealed class RestoreProofTests : IDisposable
{
    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task A_restored_file_passes_and_the_destination_is_removed()
    {
        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.Select(static finding => (finding.Name, finding.Verdict)).ShouldBe([("home", BackupVerdict.Passed), ("notes/kept.txt", BackupVerdict.Passed)]);
        Path.Exists(_scenario.Destinations.ShouldHaveSingleItem()).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task The_restore_verifies_only_the_declared_paths_in_a_new_private_directory()
    {
        // Arrange
        UnixFileMode? mode = null;
        _scenario.OnRestore = destination => mode = File.GetUnixFileMode(destination);

        // Act
        await _scenario.ProveSource();

        // Assert
        var destination = _scenario.Destinations[0];
        _scenario.ResticRuns[1].Arguments.ShouldBe(
            ["--no-cache", "--no-lock", "restore", $"{new string('a', 64)}:{_scenario.Home}", "--target", destination, "--verify", "--include", "/notes/kept.txt"]);
        mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        destination.StartsWith(_scenario.Home, StringComparison.Ordinal).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_file_that_the_snapshot_lacks_fails()
    {
        // Arrange
        _scenario.Proofs = """{ "path": "notes/kept.txt" }, { "path": "notes/lost.txt" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[2].ShouldBe(new BackupFinding("notes/lost.txt", BackupVerdict.Failed, "The snapshot does not hold the file."));
    }

    [LinuxFact]
    public async Task An_empty_file_fails()
    {
        // Arrange
        _scenario.Restored["notes/kept.txt"] = string.Empty;

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxTheory]
    [InlineData("kept", BackupVerdict.Passed)]
    [InlineData("changed", BackupVerdict.Failed)]
    public async Task A_digest_is_compared_with_the_restored_file(string content, BackupVerdict verdict)
    {
        // Arrange
        _scenario.Restored["notes/kept.txt"] = content;
        _scenario.Proofs = $$"""{ "path": "notes/kept.txt", "sha256": "{{Convert.ToHexStringLower(SHA256.HashData("kept"u8))}}" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(verdict);
        findings[1].Message.Contains("changed", StringComparison.Ordinal).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_device_is_derived_from_the_restored_certificate()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.Restored["sync/cert.pem"] = certificate.Pem;
        _scenario.Proofs = $$"""{ "path": "sync/cert.pem", "syncthingDevice": "{{certificate.Device}}" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Passed, findings[1].Message);
    }

    [LinuxFact]
    public async Task A_certificate_of_another_device_fails()
    {
        // Arrange
        _scenario.Restored["sync/cert.pem"] = TestCertificate.Create().Pem;
        _scenario.Proofs = $$"""{ "path": "sync/cert.pem", "syncthingDevice": "{{TestCertificate.Create().Device}}" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxTheory]
    [InlineData("not a certificate")]
    [InlineData("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----\n")]
    public async Task A_file_that_is_no_certificate_fails(string content)
    {
        // Arrange
        _scenario.Restored["sync/cert.pem"] = content;
        _scenario.Proofs = $$"""{ "path": "sync/cert.pem", "syncthingDevice": "{{TestCertificate.Create().Device}}" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxTheory]
    [InlineData("notes/kept.txt")]
    [InlineData("notes")]
    public async Task A_restored_link_fails_without_being_followed(string link)
    {
        // Arrange
        _scenario.OnRestore = destination =>
        {
            var path = Path.Join(destination, link);
            var outside = Path.Join(_scenario.Home, link);
            Directory.CreateDirectory(Path.Join(_scenario.Home, "notes"));
            Directory.Move(Path.Join(destination, "notes"), Path.Join(destination, "moved"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            _scenario.WriteHome("notes/kept.txt", "outside");
            File.CreateSymbolicLink(path, outside);
        };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Failed);
        Path.Exists(_scenario.Destinations[0]).ShouldBeFalse();
        File.Exists(Path.Join(_scenario.Home, "notes/kept.txt")).ShouldBeTrue();
    }

    [LinuxFact]
    public async Task A_failed_restore_is_refused_and_the_destination_is_removed()
    {
        // Arrange
        _scenario.RestoreExitCode = 1;

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        Path.Exists(_scenario.Destinations[0]).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task An_exception_of_the_restore_removes_the_destination()
    {
        // Arrange
        _scenario.OnRestore = static _ => throw new TimeoutException("too slow");

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        Path.Exists(_scenario.Destinations[0]).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Restored_directories_without_permissions_are_removed_too()
    {
        // Arrange
        _scenario.OnRestore = static destination => File.SetUnixFileMode(Path.Join(destination, "notes"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

        // Act
        await _scenario.ProveSource();

        // Assert
        Path.Exists(_scenario.Destinations[0]).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_stale_snapshot_fails_although_its_files_are_restored()
    {
        // Arrange
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now.AddDays(-9), _scenario.Home);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Failed, BackupVerdict.Passed]);
    }

    [LinuxFact]
    public async Task A_requested_snapshot_is_restored_instead_of_the_latest()
    {
        // Arrange
        var older = BackupScenario.Row(BackupScenario.Now.AddDays(-2), _scenario.Home, 'b');
        _scenario.Snapshots = $"[{older},{BackupScenario.Row(BackupScenario.Now, _scenario.Home, 'c')}]";

        // Act
        await _scenario.ProveSource(new string('B', 64));

        // Assert
        _scenario.ResticRuns[1].Arguments[3].ShouldBe($"{new string('b', 64)}:{_scenario.Home}");
    }

    [LinuxTheory]
    [InlineData("latest")]
    [InlineData("dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd")]
    public async Task A_requested_snapshot_that_is_unknown_is_not_restored(string id)
    {
        // Act
        var findings = await _scenario.ProveSource(id);

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldNotBe(BackupVerdict.Passed);
        _scenario.Destinations.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_source_without_proofs_is_refused()
    {
        // Arrange
        _scenario.Proofs = string.Empty;

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_undeclared_source_is_refused()
    {
        // Arrange
        var verifier = await _scenario.Verifier();

        // Act
        var findings = await verifier.ProveSource("other", null, TestContext.Current.CancellationToken);

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Refused);
    }

    [LinuxFact]
    public async Task A_machine_of_the_fleet_is_restored_from_its_tree_path()
    {
        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed]);
        _scenario.ResticRuns[1].Arguments[3].ShouldBe($"{new string('a', 64)}:/C/Users/example");
    }

    [LinuxTheory]
    [InlineData("spare")]
    [InlineData("laptop")]
    [InlineData("unknown")]
    public async Task A_machine_without_a_backup_or_proofs_does_not_pass(string name)
    {
        // Act
        var findings = await _scenario.ProveMachine(name);

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldNotBe(BackupVerdict.Passed);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public void A_destination_in_the_home_directory_is_refused()
    {
        // Act
        var create = () => RestoreDestination.RequireSafeParent(_scenario.Home, _scenario.Home);

        // Assert
        create.ShouldThrow<InvalidOperationException>();
    }

    [LinuxFact]
    public void A_destination_that_others_can_replace_is_refused()
    {
        // Arrange
        var parent = Directory.CreateDirectory(Path.Join(_scenario.Root, "shared"));
        File.SetUnixFileMode(parent.FullName, parent.UnixFileMode | UnixFileMode.OtherWrite);

        // Act
        var create = () => RestoreDestination.RequireSafeParent(parent.FullName, _scenario.Home);

        // Assert
        create.ShouldThrow<InvalidOperationException>();
    }

    [LinuxFact]
    public void A_replaced_destination_is_not_removed()
    {
        // Arrange
        using var destination = RestoreDestination.Create(_scenario.Home);
        Directory.Move(destination.Path, destination.Path + ".moved");
        Directory.CreateDirectory(destination.Path);

        // Act
        var dispose = destination.Dispose;

        // Assert
        dispose.ShouldThrow<IOException>();
        destination.Path.ShouldExistAsDirectory();
        Directory.Delete(destination.Path);
        Directory.Move(destination.Path + ".moved", destination.Path);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
